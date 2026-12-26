using EditBear.Movement;
using NUnit.Framework;

namespace EditBear.Tests.Movement.MoveMethod;

[NonParallelizable]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class MoveMethodCommandTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("editbear-move-");
    private readonly MovementFactory factory = new();
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly string previousDirectory = Environment.CurrentDirectory;

    [SetUp]
    public void SetUp()
    {
        Environment.CurrentDirectory = folder.FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Environment.CurrentDirectory = previousDirectory;
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void MovesTestsInSourceOrderBeforeAnchor()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("A.cs", "class A\n{\n    [Test] void Y() {}\n    [Fact] void Z() {}\n}\n");
        File.WriteAllText("B.cs", "class B\n{\n    void Last() {}\n}\n");

        // Act
        var status = sut.Run(["move-tests", "A.cs", "Z", "Y", "B.cs", "--before", "Last", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText("A.cs"), Is.EqualTo("class A\n{\n}\n"));
        Assert.That(File.ReadAllText("B.cs"),
            Is.EqualTo("class B\n{\n    [Test] void Y() {}\n\n    [Fact] void Z() {}\n    void Last() {}\n}\n"));
        Assert.That(output.ToString(), Does.Contain("moved 2 test methods. Verified 2 files"));
    }

    [TestCase("Missing", "Invalid or ambiguous selection 'Missing'.")]
    [TestCase("Other", "Invalid or ambiguous selection 'Other'.")]
    [TestCase("First", "Name conflict for 'First'.")]
    public void RejectsInvalidLaterSelectionBeforeWriting(string selector, string message)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var source = "class A { [Test] void First() {} void Other() {} }";
        File.WriteAllText("A.cs", source);
        File.WriteAllText("B.cs", "class B {}");

        // Act
        var status = sut.Run(["move-tests", "A.cs", "First", selector, "B.cs", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith(message));
        Assert.That(File.ReadAllText("A.cs"), Is.EqualTo(source));
        Assert.That(File.ReadAllText("B.cs"), Is.EqualTo("class B {}"));
    }

    [Test]
    public void PreviewDoesNotCompileUnrelatedSourcesOrUpdateFiles()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        var source = "class A { void M(int x) {} void M() {} }";
        File.WriteAllText("A.cs", source);
        File.WriteAllText("B.cs", "class B {}");
        File.WriteAllText("Invalid.cs", "class");

        // Act
        var status = sut.Run(["move-method", "A.cs", "A.M(int)", "B.cs", "--preview"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"), Is.EqualTo("Would change B.cs\nWould change A.cs\n"));
        Assert.That(File.ReadAllText("A.cs"), Is.EqualTo(source));
        Assert.That(File.ReadAllText("B.cs"), Is.EqualTo("class B {}"));
    }

    [Test]
    public void UpdatesDirectCallsAndImportsAcrossNamespaces()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        File.WriteAllText("A.cs", "using System;\nnamespace Found;\npublic class A\n{\n    public static int M(int i) => Math.Abs(i);\n    public int Self() => M(-1);\n}\n");
        File.WriteAllText("B.cs", "namespace Other;\npublic class B\n{\n}\n");
        File.WriteAllText("C.cs", "using Found;\nclass C { public int Foo() => A.M(1); }");

        // Act
        var status = sut.Run(["move-method", "A.cs", "M", "B.cs", "--update-callers", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText("A.cs"), Does.Contain("Self() => global::Other.B.M(-1);"));
        Assert.That(File.ReadAllText("B.cs"), Does.StartWith("using System;\n").And.Contain("int M(int i) => Math.Abs(i);"));
        Assert.That(File.ReadAllText("C.cs"), Does.Contain("Foo() => global::Other.B.M(1);"));
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"),
            Is.EqualTo("Changed B.cs\nChanged C.cs\nChanged A.cs\nVerified 3 written files.\n"));
    }

    [Test]
    public void RejectsMethodGroupAfterPlanningDestination()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var source = "public class A { public static int M() => 1; }";
        var caller = "class C { System.Func<int> F() => A.M; }";
        File.WriteAllText("A.cs", source);
        File.WriteAllText("B.cs", "class B {}");
        File.WriteAllText("C.cs", caller);

        // Act
        var status = sut.Run(["move-method", "A.cs", "M", "B.cs", "--update-callers", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Only direct external calls are supported."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText("A.cs"), Is.EqualTo(source));
        Assert.That(File.ReadAllText("B.cs"), Is.EqualTo("class B {}"));
        Assert.That(File.ReadAllText("C.cs"), Is.EqualTo(caller));
    }
}
