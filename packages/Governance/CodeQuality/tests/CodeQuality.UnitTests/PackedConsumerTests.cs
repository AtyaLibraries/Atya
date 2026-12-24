// <copyright file="PackedConsumerTests.cs" company="PlaceholderCompany">
// Copyright (c) PlaceholderCompany. All rights reserved.
// </copyright>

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

    private string root = string.Empty;

    public string FeedDirectory => Path.Combine(this.root, "feed");

    public string PackagesDirectory => Path.Combine(this.root, "packages");

    public string PackagePath => Path.Combine(this.FeedDirectory, $"Atya.Governance.CodeQuality.{Version}.nupkg");

    /// <summary>Gets the root of the repository this test run belongs to.</summary>
    public string RepositoryRoot => FindRepositoryRoot();

    public async ValueTask InitializeAsync()
    {
        this.root = Path.Combine(Path.GetTempPath(), "atya-codequality-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this.FeedDirectory);
        Directory.CreateDirectory(this.PackagesDirectory);

        var project = Path.Combine(FindRepositoryRoot(), "packages", "Governance", "CodeQuality", "src", "CodeQuality", "CodeQuality.csproj");
        var result = await Dotnet.RunAsync(
            this.root,
            this.PackagesDirectory,
            "pack",
            project,
            "--configuration",
            "Release",
            "--output",
            this.FeedDirectory,
            $"-p:PackageVersion={Version}",
            "--nologo");

        result.ExitCode.Should().Be(0, result.Output);
        File.Exists(this.PackagePath).Should().BeTrue(result.Output);
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            Directory.Delete(this.root, recursive: true);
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

public sealed class PackedConsumerTests(PackedPackageFixture fixture) : IClassFixture<PackedPackageFixture>
{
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

    public enum Consumer
    {
        /// <summary>A direct PackageReference with PrivateAssets=all.</summary>
        Direct,

        /// <summary>The package injected by Atya.Build.Sdk (the SDK's pin is overridden to the packed fixture version).</summary>
        ThroughBuildSdk,

        /// <summary>A consumer that already references StyleCop.Analyzers itself.</summary>
        WithOwnStyleCop,
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void ThePackedNupkg_IsContentOnly_AndDeclaresStyleCopAsARealDependency()
    {
        using var archive = ZipFile.OpenRead(fixture.PackagePath);
        var names = archive.Entries.Where(entry => entry.Name.Length > 0).Select(entry => entry.FullName).ToList();

        names.Should().Contain(
        [
            "buildTransitive/Atya.Governance.CodeQuality.props",
            "buildTransitive/Atya.Governance.CodeQuality.globalconfig",
            "buildTransitive/stylecop.json",
            "README.md",
        ]);
        names.Where(name => name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.StartsWith("analyzers/", StringComparison.Ordinal))
            .Should().BeEmpty("the central publisher's content-only policy forbids binaries; StyleCop arrives through the dependency");
        names.Where(name => Path.GetExtension(name) is ".zip" or ".nupkg" or ".snupkg" or ".gz" or ".tgz" or ".tar" or ".7z").Should().BeEmpty("no nested archive");

        var nuspec = archive.Entries.Single(entry => entry.FullName == "Atya.Governance.CodeQuality.nuspec");
        using var reader = new StreamReader(nuspec.Open());
        var text = reader.ReadToEnd();
        text.Should().Contain("<dependency id=\"StyleCop.Analyzers\"");
        text.Should().NotContain("exclude=", "no asset of the dependency may be excluded from the consumer, analyzers least of all");
    }

    [Theory]
    [InlineData(Consumer.Direct)]
    [InlineData(Consumer.ThroughBuildSdk)]
    [InlineData(Consumer.WithOwnStyleCop)]
    public async Task EveryConsumerKind_BuildsAC14Project_WithoutAD0001OrNoWarn_AndLoadsTheAnalyzersOnce(Consumer kind)
    {
        var result = await this.BuildConsumerAsync(kind);

        result.ExitCode.Should().Be(0, result.Output);
        result.Results.Select(item => item.RuleId).Should().NotContain("AD0001", "an analyzer crash is a defect, never something to suppress");
        result.ProjectText.Should().NotContain("NoWarn");
        result.Results.Count(item => item.RuleId == "SA1121").Should().Be(1, "the analyzer assembly must load once: a duplicate load reports every diagnostic twice");
    }

    [Theory]
    [InlineData(Consumer.Direct)]
    [InlineData(Consumer.ThroughBuildSdk)]
    [InlineData(Consumer.WithOwnStyleCop)]
    public async Task EveryConsumerKind_GetsTheConfiguredSeverities(Consumer kind)
    {
        var result = await this.BuildConsumerAsync(kind);
        var levels = result.Results.GroupBy(item => item.RuleId).ToDictionary(group => group.Key, group => group.First().Level);

        levels.Should().ContainKey("SA1121").WhoseValue.Should().Be("warning", "a violated StyleCop rule configured as warning");
        levels.Should().ContainKey("CA2007").WhoseValue.Should().Be("note", "CA2007 is a suggestion, never a warning or an error");
        result.Results.Where(item => item.Level == "error").Should().BeEmpty("the package must not break a consumer's build");
    }

    [Fact]
    public async Task README_QuickStart_BuildsFromThePackedPackage()
    {
        // The README of CodeQuality has no C# to compile, so its consumer setup is checked here instead: the project file shown after
        // the "consumer-setup" marker is taken from the packed README, pointed at the fixture version and built.
        string readme;
        using (var archive = ZipFile.OpenRead(fixture.PackagePath))
        using (var reader = new StreamReader(archive.Entries.Single(entry => entry.FullName == "README.md").Open()))
        {
            readme = reader.ReadToEnd();
        }

        var lines = readme.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var marker = Array.IndexOf(lines, "<!-- consumer-setup -->");
        marker.Should().BeGreaterThanOrEqualTo(0, "the README marks its consumer setup");
        lines[marker + 1].Should().Be("```xml");
        var project = string.Join('\n', lines.Skip(marker + 2).TakeWhile(line => line != "```"));
        project.Should().Contain("Atya.Governance.CodeQuality").And.Contain("<latest-stable>");
        project = project.Replace("<latest-stable>", PackedPackageFixture.Version, StringComparison.Ordinal);

        var directory = Path.Combine(Path.GetTempPath(), "atya-codequality-readme-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Fixture.csproj"), project, Ct);
            await File.WriteAllTextAsync(Path.Combine(directory, "Code.cs"), "using System;\n\nnamespace Fixture;\n\npublic static class Bad\n{\n    public static Int32 Value() => 1;\n}\n", Ct);
            await File.WriteAllTextAsync(
                Path.Combine(directory, "nuget.config"),
                $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="fixture" value="{fixture.FeedDirectory}" />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                </configuration>
                """,
                Ct);

            var build = await Dotnet.RunAsync(directory, fixture.PackagesDirectory, "build", "--configuration", "Release", "--nologo");

            build.ExitCode.Should().Be(0, build.Output);
            build.Output.Should().Contain("warning SA1121", "the setup shown in the README must switch the shared StyleCop policy on");
            build.Output.Should().NotContain("AD0001");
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

    private async Task<(int ExitCode, string Output, string ProjectText, List<(string RuleId, string Level)> Results)> BuildConsumerAsync(Consumer kind)
    {
        var directory = Path.Combine(Path.GetTempPath(), "atya-codequality-consumer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var styleCopVersion = this.ReadStyleCopVersion();
            var repositoryRoot = fixture.RepositoryRoot;
            var projectText = kind switch
            {
                Consumer.ThroughBuildSdk => $$"""
                    <Project Sdk="Atya.Build.Sdk">
                      <PropertyGroup>
                        <TargetFramework>net10.0</TargetFramework>
                        <LangVersion>14</LangVersion>
                        <Nullable>enable</Nullable>
                        <ImplicitUsings>disable</ImplicitUsings>
                        <IsPackable>true</IsPackable>
                        <PackageId>Atya.Fixture.Consumer</PackageId>
                        <AssemblyName>Atya.Fixture.Consumer</AssemblyName>
                        <RootNamespace>Atya.Fixture.Consumer</RootNamespace>
                        <NuGetAudit>false</NuGetAudit>
                      </PropertyGroup>
                      <ItemGroup>
                        <PackageVersion Update="Atya.Governance.CodeQuality" Version="{{PackedPackageFixture.Version}}" />
                      </ItemGroup>
                    </Project>
                    """,
                _ => $$"""
                    <Project Sdk="Microsoft.NET.Sdk">
                      <PropertyGroup>
                        <TargetFramework>net10.0</TargetFramework>
                        <LangVersion>14</LangVersion>
                        <Nullable>enable</Nullable>
                        <ImplicitUsings>disable</ImplicitUsings>
                        <NuGetAudit>false</NuGetAudit>
                      </PropertyGroup>
                      <ItemGroup>
                        <PackageReference Include="Atya.Governance.CodeQuality" Version="{{PackedPackageFixture.Version}}" PrivateAssets="all" />
                    {{(kind == Consumer.WithOwnStyleCop ? $"    <PackageReference Include=\"StyleCop.Analyzers\" Version=\"{styleCopVersion}\" PrivateAssets=\"all\" />" : string.Empty)}}
                      </ItemGroup>
                    </Project>
                    """,
            };

            await File.WriteAllTextAsync(Path.Combine(directory, "Fixture.csproj"), projectText, Ct);
            await File.WriteAllTextAsync(Path.Combine(directory, "Code.cs"), ConsumerCode, Ct);
            await File.WriteAllTextAsync(
                Path.Combine(directory, "nuget.config"),
                $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="fixture" value="{fixture.FeedDirectory}" />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                </configuration>
                """,
                Ct);

            if (kind == Consumer.ThroughBuildSdk)
            {
                // The SDK version is the one the repository itself builds with.
                var sdkVersion = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(repositoryRoot, "global.json"), Ct))
                    .RootElement.GetProperty("msbuild-sdks").GetProperty("Atya.Build.Sdk").GetString();
                await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), $$"""{ "msbuild-sdks": { "Atya.Build.Sdk": "{{sdkVersion}}" } }""", Ct);
                await File.WriteAllTextAsync(Path.Combine(directory, "Directory.Packages.props"), "<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup></Project>", Ct);
            }

            var build = await Dotnet.RunAsync(directory, fixture.PackagesDirectory, "build", "--configuration", "Release", "-p:ErrorLog=out.sarif", "-p:TreatWarningsAsErrors=false", "--nologo");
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

    private string ReadStyleCopVersion()
    {
        using var archive = ZipFile.OpenRead(fixture.PackagePath);
        var nuspec = archive.Entries.Single(entry => entry.FullName == "Atya.Governance.CodeQuality.nuspec");
        using var reader = new StreamReader(nuspec.Open());
        var match = System.Text.RegularExpressions.Regex.Match(reader.ReadToEnd(), "<dependency id=\"StyleCop.Analyzers\" version=\"([^\"]+)\"");
        return match.Success ? match.Groups[1].Value : throw new InvalidOperationException("The nuspec declares no StyleCop.Analyzers dependency.");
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
