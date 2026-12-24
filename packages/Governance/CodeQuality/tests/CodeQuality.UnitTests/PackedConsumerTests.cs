using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace Atya.Governance.CodeQuality.UnitTests;

/// <summary>
/// Shared setup for the packed-consumer tests: the package is packed once, into a throw-away feed, and consumers restore it from there.
/// Everything the tests assert is therefore about the nupkg that would be published, not about the source tree.
/// </summary>
public sealed class PackedPackageFixture : IAsyncLifetime
{
    public const string Version = "0.0.1-fixture";

    private string _root = string.Empty;

    public string FeedDirectory => Path.Combine(_root, "feed");

    public string PackagesDirectory => Path.Combine(_root, "packages");

    public string PackagePath => Path.Combine(FeedDirectory, $"Atya.Governance.CodeQuality.{Version}.nupkg");

    public async ValueTask InitializeAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), "atya-codequality-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(FeedDirectory);
        Directory.CreateDirectory(PackagesDirectory);

        var project = Path.Combine(FindRepositoryRoot(), "packages", "Governance", "CodeQuality", "src", "CodeQuality", "CodeQuality.csproj");
        var result = await Dotnet.RunAsync(
            _root,
            PackagesDirectory,
            "pack",
            project,
            "--configuration",
            "Release",
            "--output",
            FeedDirectory,
            $"-p:PackageVersion={Version}",
            "--nologo");

        result.ExitCode.Should().Be(0, result.Output);
        File.Exists(PackagePath).Should().BeTrue(result.Output);
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A locked temp file must not fail the run.
        }

        return ValueTask.CompletedTask;
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Atya.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Atya.slnx was not found above the test output directory.");
    }
}

internal static class Dotnet
{
    public static async Task<(int ExitCode, string Output)> RunAsync(string workingDirectory, string packagesDirectory, params string[] arguments)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        // A private package cache keeps the fixture package out of the machine cache; a private home keeps first-run noise out.
        info.Environment["NUGET_PACKAGES"] = packagesDirectory;
        info.Environment["DOTNET_NOLOGO"] = "1";
        info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        info.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output + await error);
    }
}

public sealed class PackedConsumerTests(PackedPackageFixture fixture) : IClassFixture<PackedPackageFixture>
{
    private const string ConsumerProject = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <LangVersion>14</LangVersion>
            <Nullable>enable</Nullable>
            <ImplicitUsings>disable</ImplicitUsings>
            <RestoreSources>{FEED}</RestoreSources>
            <NuGetAudit>false</NuGetAudit>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Atya.Governance.CodeQuality" Version="{VERSION}" PrivateAssets="all" />
          </ItemGroup>
        </Project>
        """;

    // C# 14 syntax that analyzers built for older language versions can crash on (AD0001): extension members, the field keyword and
    // null-conditional assignment. It also carries one StyleCop violation (SA1121) and one un-configured await (CA2007).
    private const string ConsumerCode = """
        using System;
        using System.Threading.Tasks;

        namespace Fixture;

        public static class StringExtensions
        {
            extension(string value)
            {
                public bool IsBlank => string.IsNullOrWhiteSpace(value);
            }
        }

        public sealed class Holder
        {
            public string Name
            {
                get;
                set => field = value.Trim();
            } = string.Empty;

            public Holder? Next { get; set; }

            public static void Touch(Holder? holder)
            {
                holder?.Name = "x";
            }

            public static async Task WaitAsync()
            {
                await Task.Delay(1);
            }

            public static Int32 Bad() => 1;
        }
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePackedAnalyzer_ShipsEveryAssetTheConsumerNeeds()
    {
        using var archive = ZipFile.OpenRead(fixture.PackagePath);
        var entries = archive.Entries.Select(entry => entry.FullName).ToList();

        entries.Should().Contain(
        [
            "analyzers/dotnet/cs/StyleCop.Analyzers.dll",
            "buildTransitive/Atya.Governance.CodeQuality.props",
            "buildTransitive/Atya.Governance.CodeQuality.globalconfig",
            "buildTransitive/stylecop.json",
            "README.md",
        ]);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task ACSharp14Consumer_BuildsWithoutAD0001_AndWithoutAnyNoWarn()
    {
        var diagnostics = await BuildConsumerAsync();

        diagnostics.BuildExitCode.Should().Be(0, diagnostics.Output);
        diagnostics.Results.Select(result => result.RuleId).Should().NotContain("AD0001", "an analyzer crash is a defect, never something to suppress");
        diagnostics.ProjectText.Should().NotContain("NoWarn");
    }

    [Fact]
    public async Task TheBuildTransitiveConfig_IsImported_AndSetsTheDocumentedSeverities()
    {
        var diagnostics = await BuildConsumerAsync();
        var levels = diagnostics.Results.GroupBy(result => result.RuleId).ToDictionary(group => group.Key, group => group.First().Level);

        levels.Should().ContainKey("SA1121").WhoseValue.Should().Be("warning", "a violated StyleCop rule configured as warning");
        levels.Should().ContainKey("CA2007").WhoseValue.Should().Be("note", "ATYA-025: CA2007 is a suggestion, never a warning or an error");
    }

    [Fact]
    public async Task NoPackageRule_IsAnError()
    {
        var diagnostics = await BuildConsumerAsync();

        diagnostics.Results.Where(result => result.Level == "error").Should().BeEmpty("the package must not break a consumer's build");
    }

    private async Task<(int BuildExitCode, string Output, string ProjectText, List<(string RuleId, string Level)> Results)> BuildConsumerAsync()
    {
        var directory = Path.Combine(Path.GetTempPath(), "atya-codequality-consumer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var projectText = ConsumerProject.Replace("{FEED}", fixture.FeedDirectory, StringComparison.Ordinal).Replace("{VERSION}", PackedPackageFixture.Version, StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(directory, "Fixture.csproj"), projectText, Ct);
            await File.WriteAllTextAsync(Path.Combine(directory, "Code.cs"), ConsumerCode, Ct);

            var build = await Dotnet.RunAsync(directory, fixture.PackagesDirectory, "build", "--configuration", "Release", "-p:ErrorLog=out.sarif", "--nologo");
            var sarif = Path.Combine(directory, "out.sarif");
            var results = new List<(string RuleId, string Level)>();
            if (File.Exists(sarif))
            {
                using var document = JsonDocument.Parse(await File.ReadAllTextAsync(sarif, Ct));
                foreach (var run in document.RootElement.GetProperty("runs").EnumerateArray())
                {
                    foreach (var result in run.GetProperty("results").EnumerateArray())
                    {
                        results.Add((result.GetProperty("ruleId").GetString()!, result.GetProperty("level").GetString()!));
                    }
                }
            }

            return (build.ExitCode, build.Output, projectText, results);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A locked temp file must not fail the run.
            }
        }
    }
}
