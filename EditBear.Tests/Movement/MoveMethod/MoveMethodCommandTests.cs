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

    [Test]
    [Platform("Win")]
    public void FailureToRemoveTheOriginalMethodReportsTheVerifiedDestination()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("A.cs", "class A\n{\n    [Test] void First() {}\n}\n");
        File.WriteAllText("B.cs", "class B\n{\n}\n");
        using var handle = File.Open("A.cs", FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var status = sut.Run(["move-tests", "A.cs", "First", "B.cs", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"), Is.EqualTo("Verified B.cs\nWrite failed A.cs\n"));
        Assert.That(error.ToString(), Is.Not.Empty);
        Assert.That(File.ReadAllText("A.cs"), Does.Contain("void First()"));
        Assert.That(File.ReadAllText("B.cs"), Does.Contain("void First()"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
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

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void RejectsCallerBindingToAnotherClassWithTheDestinationName(string mode)
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        var source = "namespace Library; public class A { public static int M() => 1; }";
        var destination = "namespace Library; public class B {}";
        var caller = "using Library; namespace Client; class B { public static int M() => 99; } "
            + "class Caller { public int Run() => A.M(); }";
        File.WriteAllText("A.cs", source);
        File.WriteAllText("B.cs", destination);
        File.WriteAllText("Caller.cs", caller);

        // Act
        var status = sut.Run(["move-method", "A.cs", "M", "B.cs", "--update-callers", mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("A rewritten call does not resolve to the moved method."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText("A.cs"), Is.EqualTo(source));
        Assert.That(File.ReadAllText("B.cs"), Is.EqualTo(destination));
        Assert.That(File.ReadAllText("Caller.cs"), Is.EqualTo(caller));
    }

    [Test]
    public void VerifiesCallsShiftedByImportsRemovalAndOtherRewrittenQualifiers()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var source = "using System;\nnamespace Library;\npublic class Origin\n{\n"
            + "    public static int M(int i) => Math.Abs(i);\n"
            + "    public int Run() => M(M(-1));\n}\n";
        var destination = "namespace Library;\npublic class B\n{\n    public int Run() => Origin.M(1) + Origin.M(2);\n}\n";
        var caller = "using Library; class C { public int Run() => Origin.M(3) + Other.M(); } "
            + "class Other { public static int M() => 4; }";
        File.WriteAllText("Origin.cs", source);
        File.WriteAllText("B.cs", destination);
        File.WriteAllText("C.cs", caller);

        // Act
        var status = sut.Run(["move-method", "Origin.cs", "M", "B.cs", "--update-callers", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText("Origin.cs"), Does.Contain("Run() => B.M(B.M(-1));"));
        Assert.That(File.ReadAllText("B.cs"), Does.StartWith("using System;\n").And.Contain("Run() => B.M(1) + B.M(2);"));
        Assert.That(File.ReadAllText("C.cs"), Does.Contain("Run() => B.M(3) + Other.M();"));
    }

    [Test]
    public void ResolvesConstructedGenericCallsToTheMovedDefinition()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        File.WriteAllText("A.cs", "public class A { public static T M<T>(T i) => i; }");
        File.WriteAllText("B.cs", "public class B {}");
        File.WriteAllText("Caller.cs", "class Caller { public int Run() => A.M<int>(A.M(1)); }");

        // Act
        var status = sut.Run(["move-method", "A.cs", "M", "B.cs", "--update-callers", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText("Caller.cs"), Is.EqualTo("class Caller { public int Run() => B.M<int>(B.M(1)); }"));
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
