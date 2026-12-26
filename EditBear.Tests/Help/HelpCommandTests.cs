using System.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Help;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class HelpCommandTests
{
    private const string SutPath = "EditBear.dll";

    private const string Overview = """
        Use --help COMMAND ... for examples or COMMAND --help for details.
        Prefix a write command with --summary for a timed, shareable result.
        Add --reference Library.dll before a semantic command for local metadata.
        Inspect    map, find, definition, definitions, references, callers, focus, inspect, diagnostics
        Edit       edit, add-using, refactor, move-method, move-tests, rename, change-calls, change-signature, add-dependency, propagate
        Generate   implement, extract-interface, extract-types, extract-enums, or supply class names
        Files      create-classes, create-service, move-file, move-type, delete-files (permanent). Preview with --preview.
        Shared     add-dependency Reader Writer --shared Config --create --context --apply
        Forward    change-signature Job.Load --thread token --from CancellationToken.None --preview
        Group      --next for lookups and edits, --then for C# refactors
        Patterns   callers 'Api.Get*' --count or rename 'Api.Get*' 'Fetch*' --expect 8 --preview
        Setup      install --help for Claude Code, setup [project-folder] --preview|--apply for .agents
        """ + "\n";

    private readonly Process process = new();

    [SetUp]
    public void SetUp()
    {
        process.StartInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
    }

    [TearDown]
    public void TearDown()
    {
        process.Dispose();
    }

    [TestCase("--summary")]
    [TestCase("--summary --help")]
    public async Task StandaloneSummaryShowsWriteExamplesAndDetails(string arguments)
    {
        // Arrange
        process.StartInfo.Arguments = $"{SutPath} {arguments}";

        // Act
        process.Start();
        var readOutput = process.StandardOutput.ReadToEndAsync();
        var readError = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var stdout = await readOutput;
        var stderr = await readError;

        // Assert
        Assert.That(stderr, Is.Empty);
        Assert.That(process.ExitCode, Is.Zero);
        Assert.That(stdout, Does.StartWith("--summary rename ").And.Contain("Prefix a write with --summary"));
    }

    [TestCase("--help", 0, Overview, "")]
    [TestCase("help", 0, Overview, "")]
    [TestCase("help --help", 0, Overview, "")]
    [TestCase("", 1, "", Overview)]
    public async Task OverviewUsesExpectedExitCodeAndStreams(
        string arguments,
        int expectedExitCode,
        string expectedOutput,
        string expectedError)
    {
        // Arrange
        process.StartInfo.Arguments = $"{SutPath} {arguments}";

        // Act
        process.Start();
        var readOutput = process.StandardOutput.ReadToEndAsync();
        var readError = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var stdout = await readOutput;
        var stderr = await readError;

        // Assert
        Assert.That(stderr.ReplaceLineEndings("\n"), Is.EqualTo(expectedError.ReplaceLineEndings("\n")));
        Assert.That(process.ExitCode, Is.EqualTo(expectedExitCode));
        Assert.That(stdout.ReplaceLineEndings("\n"), Is.EqualTo(expectedOutput.ReplaceLineEndings("\n")));
    }
}
