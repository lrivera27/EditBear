using System.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Help;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class HelpCommandTests
{
    private const string SutPath = "EditBear.dll";

    private const string Overview = "Usage: EditBear <command>\n"
        + "  find <name> <file.cs>    Locate class declarations.\n"
        + "  map [directory]    List projects and declared references.\n"
        + "  focus <terms> [--root directory]    Show relevant source and test excerpts.\n"
        + "  focus --task [--root directory]    Read a task from stdin.\n"
        + "  help, --help    Show this overview.\n";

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
        Assert.That(stderr.ReplaceLineEndings("\n"), Is.EqualTo(expectedError));
        Assert.That(process.ExitCode, Is.EqualTo(expectedExitCode));
        Assert.That(stdout.ReplaceLineEndings("\n"), Is.EqualTo(expectedOutput));
    }
}
