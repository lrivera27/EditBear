using System.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Help;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class HelpCommandTests
{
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

    [TestCase("--help")]
    [TestCase("help")]
    [TestCase("help --help")]
    public async Task HelpRequestPrintsOverviewAndExitsSuccessfully(string arguments)
    {
        // Arrange
        const string sutPath = "EditBear.dll";
        process.StartInfo.Arguments = $"{sutPath} {arguments}";
        var expectedOverview = "Usage: EditBear <command>" + Environment.NewLine
            + "  help, --help    Show this overview." + Environment.NewLine;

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
        Assert.That(stdout, Is.EqualTo(expectedOverview));
    }
}
