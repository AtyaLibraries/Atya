namespace Atya.Tooling.Cli.UnitTests;

/// <summary>
/// The doctor audits a repository that holds exactly one package: a <c>Cli.sln</c>, a root
/// <c>global.json</c>, <c>Directory.Packages.props</c> and so on. This package now lives in the
/// <c>AtyaLibraries/Atya</c> monorepo under <c>packages/Cli</c>, where those files are shared at the
/// repository root. To keep testing the doctor against a single-package repository layout, the tests
/// audit a temporary view of the old layout: the package directory plus the shared root files.
/// </summary>
internal static class RepositoryView
{
    private static readonly string[] s_sharedRootFiles = [".editorconfig", ".gitattributes", ".gitignore", "renovate.json", "global.json"];

    private static readonly string[] s_excludedDirectories = ["bin", "obj", "TestResults", "artifacts", "BenchmarkDotNet.Artifacts", ".git"];

    private static readonly Lazy<string> s_root = new(Create);

    internal static string Root => s_root.Value;

    private static string Create()
    {
        string packageRoot = FindAncestor(
            AppContext.BaseDirectory,
            directory => Directory.Exists(Path.Combine(directory, "src", "Cli")) && Directory.Exists(Path.Combine(directory, "tests")));
        string monorepoRoot = FindAncestor(packageRoot, directory => File.Exists(Path.Combine(directory, "Atya.slnx")));

        // The doctor derives the repository name from the directory name, so the view is called "Cli".
        string container = Path.Combine(Path.GetTempPath(), "atya-cli-repository-" + Guid.NewGuid().ToString("N"));
        string view = Path.Combine(container, "Cli");
        CopyDirectory(packageRoot, view);
        foreach (string project in Directory.EnumerateFiles(view, "*.csproj", SearchOption.AllDirectories))
        {
            File.WriteAllText(
                project,
                File.ReadAllText(project).Replace("https://github.com/AtyaLibraries/Atya", "https://github.com/AtyaLibraries/Cli", StringComparison.Ordinal));
        }

        // The workflow files the package had when it was a repository of its own.
        string workflows = Path.Combine(view, ".github", "workflows");
        Directory.CreateDirectory(workflows);
        foreach (string fixture in Directory.EnumerateFiles(Path.Combine(view, "tests", "Cli.UnitTests", "LegacyRepositoryFiles"), "*.yml.fixture"))
        {
            File.Copy(fixture, Path.Combine(workflows, Path.GetFileName(fixture)[..^".fixture".Length]));
        }

        foreach (string file in s_sharedRootFiles)
        {
            File.Copy(Path.Combine(monorepoRoot, file), Path.Combine(view, file), overwrite: true);
        }

        // The package's former single-repository central package versions (benchmarking only).
        File.WriteAllText(
            Path.Combine(view, "Directory.Packages.props"),
            """
            <Project>
                <PropertyGroup>
                    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
                    <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
                </PropertyGroup>
                <ItemGroup Label="Benchmarking">
                    <PackageVersion Include="BenchmarkDotNet" Version="0.15.8" />
                </ItemGroup>
            </Project>
            """.ReplaceLineEndings("\r\n") + "\r\n");
        File.WriteAllText(Path.Combine(view, "Cli.sln"), string.Empty);

        AppDomain.CurrentDomain.ProcessExit += (_, _) => TryDelete(container);
        return view;
    }

    private static string FindAncestor(string start, Func<string, bool> predicate)
    {
        for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
        {
            if (predicate(directory.FullName))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"No matching ancestor directory was found above '{start}'.");
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            if (Array.IndexOf(s_excludedDirectories, Path.GetFileName(directory)) < 0)
            {
                CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
            }
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup of the temporary directory.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup of the temporary directory.
        }
    }
}
