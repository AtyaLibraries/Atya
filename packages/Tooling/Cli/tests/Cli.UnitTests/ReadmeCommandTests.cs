namespace Atya.Tooling.Cli.UnitTests;

/// <summary>
/// ATYA-073: the commands the README documents are real. A CLI quick start cannot be compiled, so each documented
/// command line is run (or, for the online ones, run without --online to prove it is a known command that is gated).
/// </summary>
public sealed class ReadmeCommandTests
{
    [Fact]
    public async Task Every_Documented_Command_Is_Accepted_By_The_Cli()
    {
        var commands = DocumentedCommands().ToList();
        commands.Should().Contain(command => command.SequenceEqual(new[] { "doctor", "--ci" }), "the quick start documents atya doctor --ci");
        commands.Should().Contain(command => command.Contains("release") && command.Contains("--online"));

        foreach (var command in commands)
        {
            var offline = command.Where(static token => token != "--online").ToArray();
            var online = command.Contains("--online");
            var arguments = offline is ["--version"] ? offline : offline.Concat(["--working-directory", RepositoryView.Root]).ToArray();

            var result = await CaptureAsync(arguments);

            if (online)
            {
                result.ExitCode.Should().Be(CliExitCodes.InvalidArguments, $"'atya {string.Join(' ', command)}' needs --online");
                result.Error.Should().Contain("--online", $"'atya {string.Join(' ', command)}' is a real command gated behind --online");
            }
            else
            {
                result.ExitCode.Should().Be(CliExitCodes.Success, $"'atya {string.Join(' ', command)}' is documented as working offline");
            }
        }
    }

    [Fact]
    public async Task Every_Command_The_Readme_Says_Is_Refused_Is_Refused()
    {
        var refused = ReadmeText().Split('\n').Single(static line => line.StartsWith("Refused in v1:", StringComparison.Ordinal));
        var names = refused.Split('`').Where(static (_, index) => index % 2 == 1).ToList();

        names.Should().NotBeEmpty();
        foreach (var name in names)
        {
            // Some cut commands are only recognised with an argument (for example `add <something>`).
            var bare = await CaptureAsync(name);
            var result = bare.Error.Contains("cut from Atya CLI v1", StringComparison.Ordinal) ? bare : await CaptureAsync(name, "example");

            result.ExitCode.Should().Be(CliExitCodes.InvalidArguments, name);
            result.Error.Should().Contain("cut from Atya CLI v1", name);
        }
    }

    private static IEnumerable<string[]> DocumentedCommands()
    {
        var inBash = false;
        foreach (var raw in ReadmeText().Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inBash = line == "```bash";
                continue;
            }

            if (inBash && line.StartsWith("atya ", StringComparison.Ordinal))
            {
                // Placeholders such as <vNew> stand for a version; the command shape is what is checked.
                yield return line[5..].Replace("<vNew>", "0.1.0", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            }
        }
    }

    private static string ReadmeText()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Atya.slnx")))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull("the monorepo root must be above the test output");
        return File.ReadAllText(Path.Combine(directory!.FullName, "packages", "Tooling", "Cli", "src", "Cli", "README.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static async Task<(int ExitCode, string Output, string Error)> CaptureAsync(params string[] args)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();
        try
        {
            Console.SetOut(output);
            Console.SetError(error);
            var exitCode = await Program.Main(args).ConfigureAwait(false);
            return (exitCode, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }
}
