using EditBear.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Diagnostics;

public class DiagnosticLogTests
{
    [TestCase("--build", "", "Missing or invalid --build exit code.\n")]
    [TestCase("--build", "dotnet test exit code 0", "Missing or invalid --build exit code.\n")]
    [TestCase("--test", "dotnet test exit code bad", "Missing or invalid --test exit code.\n")]
    [TestCase("--test", "dotnet test exit code 0\nmore", "Missing or invalid --test exit code.\n")]
    [TestCase("--build", "dotnet build exit code 0\ndotnet build exit code 0", "Missing or invalid --build exit code.\n")]
    [TestCase("--test 1", "dotnet build exit code 0", "Duplicate exit code.\n")]
    [TestCase("--build 0", "dotnet build exit code bad", "Duplicate exit code.\n")]
    public void InvalidExitMarkerSuppressesTheReport(string options, string marker, string expected)
    {
        // Arrange
        using var input = new StringReader("warning: sample\n" + marker);
        using var output = new StringWriter();
        using var error = new StringWriter { NewLine = "\n" };
        var arguments = ("diagnostics " + options)
            .Split(' ')
            .ToList();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(arguments);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.EqualTo(expected));
    }

    [TestCase("Build succeeded.", "Build succeeded.\n", 0)]
    [TestCase("Build succeeded.\n2 Error(s)", "Build FAILED.\n", 1)]
    [TestCase("Build FAILED.\nBuild succeeded.", "Build FAILED.\n", 1)]
    [TestCase("Build succeeded.\ndotnet build exit code 5", "Build succeeded.\n", 0)]
    [TestCase("", "Incomplete or unknown build result.\n", 1)]
    [TestCase("1>error: a\n2:3> warning: b\nerror: a\nwarning: c", "warning: b\nwarning: c\nerror: a\nBuild FAILED.\n", 1)]
    public void PlainReportGroupsDistinctWarningsBeforeErrors(string log, string expected, int code)
    {
        // Arrange
        using var input = new StringReader(log);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics"]);

        // Assert
        Assert.That(status, Is.EqualTo(code));
        Assert.That(output.ToString(), Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }

    [TestCase("dotnet build exit code 0", "Unknown build result. Check the original output and exit code.\n", 1)]
    [TestCase("Build succeeded.\n0 Error(s)\n1> dotnet build exit code 0", "Build succeeded.\n", 0)]
    [TestCase("Build succeeded.\ndotnet build exit code 0", "Incomplete or unknown build result.\n", 1)]
    [TestCase("Build FAILED.\ndotnet build exit code 23", "Build FAILED.\n", 23)]
    [TestCase("dotnet build exit code 255", "Build exit 255.\n", 255)]
    [TestCase("dotnet build exit code 256", "Build exit 256.\n", 1)]
    [TestCase("dotnet build exit code -1", "Build exit -1.\n", 1)]
    public void BuildRequiresAnErrorCountAndPreservesPortableExitCodes(string log, string expected, int code)
    {
        // Arrange
        using var input = new StringReader(log);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--build"]);

        // Assert
        Assert.That(status, Is.EqualTo(code));
        Assert.That(output.ToString(), Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void SuccessfulExitWithoutBuildEvidenceIsUnknown()
    {
        // Arrange
        using var input = new StringReader("Some unrelated output");
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--build", "0"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.EqualTo("Unknown build result. Check the original output and exit code.\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void SavedBuildShowsOneRelativeDiagnosticOfEachKind()
    {
        // Arrange
        var path = Path.GetFullPath("Demo.cs");
        using var input = new StringReader($"{path}: warning: a\nwarning: b\nfatal error: c\nerror: d\nwarning: b");
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--build", "9"]);

        // Assert
        Assert.That(status, Is.EqualTo(9));
        Assert.That(output.ToString(), Is.EqualTo("Demo.cs: warning: a (+1 more)\nfatal error: c (+1 more)\nBuild FAILED.\n"));
        Assert.That(error.ToString(), Is.Empty);
    }
}
