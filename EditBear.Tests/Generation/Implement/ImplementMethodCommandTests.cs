using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.Generation.Implement;

[NonParallelizable]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ImplementMethodCommandTests
{
    private const string SelectedOverload = "class C : I\r\n{\r\n    public int Read() => 0;\r\n    public int Read(int i)\r\n"
        + "    {\r\n        i++;\r\n        return i;\r\n    }\r\n}\r\n";

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-method-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly GenerationFactory factory = new();
    private readonly string previousDirectory = Environment.CurrentDirectory;

    [SetUp]
    public void SetUp()
    {
        Environment.CurrentDirectory = root.FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Environment.CurrentDirectory = previousDirectory;
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [TestCase(" ", "Expected nonblank statements.")]
    [TestCase("return", "Expected valid statements.")]
    [TestCase("#region sample\nreturn 1;\n#endregion", "Expected valid statements.")]
    public void RejectsInvalidBodyBeforeLoadingProject(string body, string message)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);

        // Act
        var status = sut.Run(["implement", "I.cs", "C.cs", "--method", "Read", "--body", body, "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(message));
        Assert.That(output.ToString(), Is.Empty);
    }

    [TestCase("Read(int)")]
    [TestCase("I.Read(int)")]
    public void InsertsSelectedOverloadWithTargetLineEndings(string selector)
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("I.cs", "interface I { int Read(); int Read(int i); }");
        File.WriteAllText("C.cs", "class C : I\r\n{\r\n    public int Read() => 0;\r\n}\r\n");

        // Act
        var status = sut.Run(["implement", "I.cs", "C.cs", "--method", selector, "--body", "i++;\nreturn i;", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Contain($"implemented {selector}"));
        Assert.That(File.ReadAllText("C.cs"), Is.EqualTo(SelectedOverload));
    }

    [TestCase("Read", "Method is missing or ambiguous.")]
    [TestCase("Read()", "Class already implements Read().")]
    [TestCase("Read(string)", "Method is missing or ambiguous.")]
    public void RejectsInvalidSelectionWithoutChangingTarget(string selector, string message)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var original = "class C : I { public int Read() => 0; }";
        File.WriteAllText("I.cs", "interface I { int Read(); int Read(int i); }");
        File.WriteAllText("C.cs", original);

        // Act
        var status = sut.Run(["implement", "I.cs", "C.cs", "--method", selector, "--body", "return 2;", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(message));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText("C.cs"), Is.EqualTo(original));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void CompilerRejectsBodyIncompatibleWithContract(string mode)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var original = "class C : I {}";
        File.WriteAllText("I.cs", "interface I { int Read(); }");
        File.WriteAllText("C.cs", original);

        // Act
        var status = sut.Run(["implement", "I.cs", "C.cs", "--method", "Read", "--body", "return false;", mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("CS0029"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText("C.cs"), Is.EqualTo(original));
    }
}
