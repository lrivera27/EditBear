using EditBear.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Diagnostics;

[NonParallelizable]
public class DiagnosticContextTests
{
    private DirectoryInfo? _root;
    private string? _previousDirectory;

    [SetUp]
    public void PrepareSource()
    {
        _previousDirectory = Environment.CurrentDirectory;
        _root = Directory.CreateTempSubdirectory();
        Environment.CurrentDirectory = _root.FullName;
        File.WriteAllText("Demo.cs", "class Demo\n{\n    void Check(int i)\n    {\n        Bad();\n    }\n}");
    }

    [TearDown]
    public void RestoreDirectory()
    {
        if (_previousDirectory != null)
            Environment.CurrentDirectory = _previousDirectory;

        _root?.Delete(true);
    }

    [Test]
    public void ContextPrefersTheFirstLocatedCompilerErrorAndIncludesItsMember()
    {
        // Arrange
        using var input = new StringReader("error: first\nDemo.cs(5,9): error CS0001: broken\nerror: next");
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--context"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.EqualTo("Demo.cs(5,9): error CS0001: broken\nDemo.Check(int)\n 4 |     {\n>5 |         Bad();\n 6 |     }\nBuild FAILED.\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [TestCase("error: first\nerror: next", "error: first\nBuild FAILED.\n", 1)]
    [TestCase("warning: first\nBuild succeeded.", "Build succeeded.\n", 0)]
    [TestCase("demo.cs(5,9): error CS1:", "demo.cs(5,9): error CS1:\nSource context unavailable.\nBuild FAILED.\n", 1)]
    [TestCase("sub\\..\\Demo.cs(5,9): error CS1:", "sub\\..\\Demo.cs(5,9): error CS1:\nSource context unavailable.\nBuild FAILED.\n", 1)]
    [TestCase("Demo.cs(5,99): error CS1:", "Demo.cs(5,99): error CS1:\nSource context unavailable.\nBuild FAILED.\n", 1)]
    [TestCase("Demo.cs(0,1): error CS1:", "Demo.cs(0,1): error CS1:\nSource context unavailable.\nBuild FAILED.\n", 1)]
    public void MissingOrUnsafeContextPreservesTheBuildResult(string log, string expected, int code)
    {
        // Arrange
        using var input = new StringReader(log);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(["diagnostics", "--context"]);

        // Assert
        Assert.That(status, Is.EqualTo(code));
        Assert.That(output.ToString(), Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }
}
