using EditBear.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Diagnostics;

public class DiagnosticTestRunTests
{
    private const string Start = "Test run for obj\\A.dll (net10.0)\n";
    private const string Passed = "Passed! - Failed: 0, Passed: 2, Skipped: 1, Total: 3, Duration: 1 s - A.dll (net10.0)\n";
    private const string Failed = "Failed! - Failed: 1, Passed: 0, Skipped: 0, Total: 1, Duration: 1 s - A.dll (net10.0)\n";
    private const string Skipped = "Skipped! - Failed: 0, Passed: 0, Skipped: 3, Total: 3, Duration: 1 s - A.dll (net10.0)\n";
    private const string Invalid = "Passed! - Failed: 0, Passed: 2, Skipped: 1, Total: 2, Duration: 1 s - A.dll (net10.0)\n";

    [TestCase(Start + Passed + Start + Passed, "4 passed, 2 skipped.\n", 0)]
    [TestCase(Start + Passed + Start, "Incomplete or unknown test result.\n", 1)]
    [TestCase(Start + Passed + Start + Invalid, "Incomplete or unknown test result.\n", 1)]
    [TestCase(Start + Passed + Passed, "Incomplete or unknown test result.\n", 1)]
    [TestCase(Start + Skipped, "No tests ran. 3 skipped.\n", 1)]
    [TestCase(Start + Passed + "error: x\n", "error: x\nIncomplete or unknown test result.\n", 1)]
    [TestCase(Start + Passed + "Failed X\n", "Failed X\nIncomplete or unknown test result.\n", 1)]
    [TestCase("No test matches this filter.\n", "No tests matched.\n", 1)]
    public void TestSuccessRequiresCompleteConsistentRuns(string log, string expected, int code)
    {
        // Arrange
        using var input = new StringReader(log + "dotnet test exit code 0");
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--test"]);

        // Assert
        Assert.That(status, Is.EqualTo(code));
        Assert.That(output.ToString(), Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }

    [TestCase(Start + Passed, "Test exit 7.\n")]
    [TestCase(Start + Passed + "Test Run Aborted.\nBuild FAILED.", "Test Run Aborted.\n")]
    [TestCase(Start + Passed + Start + Failed + "Test Run Failed.", "1 failed, 2 passed, 1 skipped.\n")]
    [TestCase("Build FAILED.", "Build FAILED.\n")]
    [TestCase("Test Run Failed.", "Test Run Failed.\n")]
    public void TestReportPrefersFailedTotalsThenFirstProblemThenExitStatus(string log, string expected)
    {
        // Arrange
        using var input = new StringReader(log);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--test", "7"]);

        // Assert
        Assert.That(status, Is.EqualTo(7));
        Assert.That(output.ToString(), Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void FailedTestIncludesOnlyTheFirstFailureAndItsFirstSourceFrame()
    {
        // Arrange
        var path = Path.GetFullPath("Demo.cs");
        var log = Start + "Failed A\nError Message:\na\nb\nc\nd\nStack Trace:\n"
            + $"at A.Call() in {path}:line 12\nat Z.Run() in {path}:line 20\nFailed B\nError Message:\nother\n"
            + Failed;
        using var input = new StringReader(log);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--test", "0"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.EqualTo("Failed A\na\nb\nc\nDemo.cs:line 12\n1 failed, 0 passed.\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void TestMessagesAreClippedBeforePathsAreShortened()
    {
        // Arrange
        var path = Path.GetFullPath("q");
        var message = new string('m', 199);
        var log = Start + $"Failed A\nError Message:\n{message}{path}\n" + Failed;
        using var input = new StringReader(log);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--test", "0"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Match(@"^Failed A\nm{199}.\.\.\.\n1 failed, 0 passed\.\n$"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void LongMessagesAreClippedButSourceFramesStayIntactInOrder()
    {
        // Arrange
        var message = new string('m', 201);
        var frame = new string('f', 240);
        var log = Start + $"Failed A\nError Message:\n{message}\nStack Trace:\nat A.Call() in {frame}.cs:line 8\n"
            + "Error Message:\nafter frame\n" + Failed;
        using var input = new StringReader(log);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--test", "0"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Match(@"^Failed A\nm{200}\.\.\.\nf{240}\.cs:line 8\nafter frame\n1 failed, 0 passed\.\n$"));
        Assert.That(error.ToString(), Is.Empty);
    }
}
