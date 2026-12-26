using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.Group;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class GroupParametersTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private string Source => Path.Combine(folder.FullName, "Item.cs");

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    private const string Original = "class Item { int Read(int x, int y = 2) => x + y; int Load() => Read(1); }";
    private string Generated => Path.Combine(folder.FullName, "ReadArgs.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Source, Original);
    }

    [TestCase("1")]
    [TestCase("x")]
    public void LaterStepsCanRenamePropertiesInANewParameterClass(string first)
    {
        // Arrange
        var sut = CreateCommand(summary: true);

        // Act
        var exit = sut.Run(["refactor", "change-signature", "Item.Read", "--group", first, "ReadArgs args",
            "--then", "rename", "ReadArgs.X", "Left", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Item { int Read(ReadArgs args) => args.Left + args.Y; int Load() => Read(new global::ReadArgs { Left = 1 }); }"));
        Assert.That(File.ReadAllText(Generated), Is.EqualTo("internal class ReadArgs\n{\n    public int Left { get; set; }\n    public int Y { get; set; } = 2;\n}\n"));
        Assert.That(output.ToString(), Does.Contain("grouped parameters into ReadArgs and updated 1 calls, then renamed ReadArgs.X to Left (0 calls, 2 other uses). Verified 2 files"));
    }

    [Test]
    public void FailingALaterStepDiscardsTheGeneratedClassAndTheCallerUpdates()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["refactor", "change-signature", "Item.Read", "--group", "1", "ReadArgs args",
            "--then", "rename", "ReadArgs.X", "Y", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Conflict with an existing identifier."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
        Assert.That(File.Exists(Generated), Is.False);
    }

    [Test]
    public void PreviewListsTheParameterClassWithoutCreatingIt()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Read", "--group", "x", "ReadArgs args",
            "--root", folder.FullName, "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Would change Item.cs").And.Contain("Would change ReadArgs.cs"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
        Assert.That(File.Exists(Generated), Is.False);
    }

    [Test]
    public void AnExistingClassFileIsNeverReplaced()
    {
        // Arrange
        File.WriteAllText(Generated, "class Existing {}");
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Read", "--group", "1", "ReadArgs args",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Destination already exists:"));
        Assert.That(File.ReadAllText(Generated), Is.EqualTo("class Existing {}"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [TestCase("--preview", "Load(1, 2) + Load(null)")]
    [TestCase("--apply", "Load(1, 2) + Load(null)")]
    [TestCase("--preview", "Load(Load(null), 2)")]
    [TestCase("--apply", "Load(1, Load(null))")]
    public void GroupingRejectsAnExistingCallThatWouldSwitchOverloads(string mode, string call)
    {
        // Arrange
        var original = $"class Item {{ int Load(int x, int y) => x + y; int Load(object value) => 0; int Go() => {call}; }}";
        File.WriteAllText(Source, original);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Load(int,int)", "--group", "1", "ReadArgs args",
            "--root", folder.FullName, mode]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("This would change binding at").And.Contain("for Load. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
        Assert.That(File.Exists(Generated), Is.False);
    }

    [TestCase("Load(1, 2) + Load(3)", "Load(new global::ReadArgs { X = 1, Y = 2 }) + Load(3)")]
    [TestCase("Load(10 + 10 + 10 + Load(3), 2)", "Load(new global::ReadArgs { X = 10 + 10 + 10 + Load(3), Y = 2 })")]
    public void GroupingCountsOnlyRewrittenCallsWhenAnotherOverloadStillMatches(string call, string expected)
    {
        // Arrange
        File.WriteAllText(Source, $"class Item {{ int Load(int x, int y) => x + y; int Load(object value) => 0; int Go() => {call}; }}");
        var sut = CreateCommand(summary: true);

        // Act
        var exit = sut.Run(["change-signature", "Item.Load(int,int)", "--group", "1", "ReadArgs args",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("grouped parameters into ReadArgs and updated 1 calls. Verified 2 files"));
        Assert.That(File.ReadAllText(Source), Does.Contain(expected));
    }

    [TestCase("Load(Load(1, 2), 3)", "Load(new global::ReadArgs { X = Load(new global::ReadArgs { X = 1, Y = 2 }), Y = 3 })")]
    [TestCase("Load(y: 1, x: Load(2, 3))", "Load(new global::ReadArgs { Y = 1, X = Load(new global::ReadArgs { X = 2, Y = 3 }) })")]
    public void GroupsNestedCallsAndPreservesArgumentOrder(string call, string expected)
    {
        // Arrange
        File.WriteAllText(Source, $"class Item {{ int Load(int x, int y) => x + y; int Go() => {call}; }}");
        var sut = CreateCommand(summary: true);

        // Act
        var exit = sut.Run(["change-signature", "Item.Load(int,int)", "--group", "1", "ReadArgs args",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("updated 2 calls. Verified 2 files"));
        Assert.That(File.ReadAllText(Source), Does.Contain(expected));
    }

    private RefactoringCommand CreateCommand(bool summary = false)
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], summary, writer);
    }
}
