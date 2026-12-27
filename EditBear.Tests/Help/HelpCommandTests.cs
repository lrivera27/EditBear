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

    private readonly Process sut = new();

    [SetUp]
    public void SetUp()
    {
        sut.StartInfo = new ProcessStartInfo("dotnet")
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
        sut.Dispose();
    }

    [TestCase("--summary")]
    [TestCase("--summary --help")]
    public async Task StandaloneSummaryShowsWriteExamplesAndDetails(string arguments)
    {
        // Arrange
        sut.StartInfo.Arguments = $"{SutPath} {arguments}";

        // Act
        var result = await RunCli();

        // Assert
        Assert.That(result.Error, Is.Empty);
        Assert.That(result.ExitCode, Is.Zero);
        Assert.That(result.Output, Does.StartWith("--summary rename ").And.Contain("Prefix a write with --summary"));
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
        sut.StartInfo.Arguments = $"{SutPath} {arguments}";
        var expectedStdout = expectedOutput.ReplaceLineEndings("\n");
        var expectedStderr = expectedError.ReplaceLineEndings("\n");

        // Act
        var result = await RunCli();

        // Assert
        Assert.That(result.Error.ReplaceLineEndings("\n"), Is.EqualTo(expectedStderr));
        Assert.That(result.ExitCode, Is.EqualTo(expectedExitCode));
        Assert.That(result.Output.ReplaceLineEndings("\n"), Is.EqualTo(expectedStdout));
    }

    [TestCase("help rename unknown", "Unknown command 'unknown'.")]
    [TestCase("help edit replace --wrong", "Unknown edit operation '--wrong'.")]
    [TestCase("edit --help --in=1 --replace=", "Unknown edit operation '--replace='.")]
    [TestCase("install", "Use install --help")]
    public async Task InvalidTopicRejectsAllRequestedSections(string arguments, string message)
    {
        // Arrange
        sut.StartInfo.Arguments = $"{SutPath} {arguments}";

        // Act
        var result = await RunCli();

        // Assert
        Assert.That(result.ExitCode, Is.EqualTo(1));
        Assert.That(result.Output, Is.Empty);
        Assert.That(result.Error, Does.StartWith(message));
    }

    [Test]
    public async Task ProjectHelpShowsAnEditBatchWithoutBuildSnapshotCommands()
    {
        // Arrange
        sut.StartInfo.Arguments = $"{SutPath} edit --help project-references";

        // Act
        var result = await RunCli();

        // Assert
        Assert.That(result.ExitCode, Is.Zero);
        Assert.That(result.Output, Does.Contain("--next Tests/RuleTests.cs").And.Contain("edit --help snapshot"));
        Assert.That(result.Output, Does.Not.Contain("dotnet msbuild"));
    }

    [Test]
    public async Task SnapshotHelpIncludesBothSupportedCaptureCommands()
    {
        // Arrange
        sut.StartInfo.Arguments = $"{SutPath} edit --help snapshot";

        // Act
        var result = await RunCli();

        // Assert
        Assert.That(result.ExitCode, Is.Zero);
        Assert.That(result.Output, Does.Contain("dotnet msbuild Specs.csproj -t:Build -getItem:ReferencePath"));
        Assert.That(result.Output, Does.Contain("dotnet msbuild Specs.csproj -t:Build -p:PreserveCompilationContext=true"));
    }

    [TestCase("edit --help apply preview next")]
    [TestCase("help edit --apply --preview --next")]
    public async Task AliasesShareOneEditSection(string arguments)
    {
        // Arrange
        sut.StartInfo.Arguments = $"{SutPath} {arguments}";

        // Act
        var result = await RunCli();

        // Assert
        Assert.That(result.ExitCode, Is.Zero);
        Assert.That(result.Error, Is.Empty);
        Assert.That(result.Output.Split("List files before edits."), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task ScopedTotalHelpShowsBothCountGuards()
    {
        // Arrange
        sut.StartInfo.Arguments = $"{SutPath} edit --help replace-total";

        // Act
        var result = await RunCli();

        // Assert
        Assert.That(result.ExitCode, Is.Zero);
        Assert.That(result.Error, Is.Empty);
        Assert.That(result.Output, Does.Contain("--in 'Fetch*' --replace-total 25 100 --preview"));
        Assert.That(result.Output, Does.Contain("--in=8 'Fetch*' --replace-total=12 25 100 --apply"));
    }

    private async Task<CliResult> RunCli()
    {
        sut.Start();
        var readOutput = sut.StandardOutput.ReadToEndAsync();
        var readError = sut.StandardError.ReadToEndAsync();
        await sut.WaitForExitAsync();

        return new CliResult
        {
            ExitCode = sut.ExitCode,
            Output = await readOutput,
            Error = await readError
        };
    }
}
