using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.Members;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class WildcardMemberTests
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

    private const string Original = "class Item { int ReadA(int x) => x; int ReadB(int x) => x; int Use() => ReadA(1) + ReadB(2); }";

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Source, Original);
    }

    [Test]
    public void WildcardRenameUsesEachCaptureOnceAndCombinesTheCounts()
    {
        // Arrange
        var sut = CreateCommand(summary: true);

        // Act
        var exit = sut.Run(["rename", "Item.Read*", "Load*", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.StartWith("Matched 2 members"));
        Assert.That(output.ToString(), Does.Contain("renamed 2 members to Load* (2 declarations, 2 calls). Verified 1 file"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Item { int LoadA(int x) => x; int LoadB(int x) => x; int Use() => LoadA(1) + LoadB(2); }"));
    }

    [Test]
    public void MissingLiteralForSecondMemberDiscardsTheFirstReplacement()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-calls", "Item.Read*(int)", "--argument", "1", "--replace", "1", "5",
            "--expect", "2", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Item.ReadB(int): No call sites matched. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public void FirstUnsafeCallStopsBeforeValidatingTheNextSignature()
    {
        // Arrange
        var source = "class Item { int ReadA(int x) => 1; int ReadB(int x = 0) => 2; int Use() => ReadA(ReadB()); }";
        File.WriteAllText(Source, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Read*(int)", "--remove", "x",
            "--expect", "2", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Item.ReadA(int): Cannot remove an argument with possible side effects. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(source));
    }

    [TestCase("Item.Read*(int)")]
    [TestCase("Item.Read?(int)")]
    public void PreviewReportsAllMatchesWithoutRequiringAnExpectedCount(string selector)
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", selector, "--add", "bool flag", "--argument", "true",
            "--root", folder.FullName, "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.StartWith("Matched 2 members"));
        Assert.That(output.ToString(), Does.Contain("Planned declarations: 2, call sites: 2."));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public void ApplyingWildcardSignaturesRequiresTheExpectedCount()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Read*(int)", "--add", "bool flag", "--argument", "true",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Matched 2 members. Check --expect."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public void RejectsAPatternThatWouldRedirectAnExistingDestinationUse()
    {
        // Arrange
        var source = """
            class Base { public int LoadB() => 0; }
            class Item : Base
            {
                int ReadA() => 1;
                int ReadB() => 2;
                int Use() => ReadA() + LoadB() + ReadB();
            }
            """;
        File.WriteAllText(Source, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Item.Read*", "Load*", "--expect", "2", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("change binding").And.Contain("for LoadB. No files written."));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(source));
    }

    [Test]
    public void OverlappingSourceAndDestinationNamesReportTheFirstConflict()
    {
        // Arrange
        var source = "enum Mode { View, ViewAll, ViewAllAll }";
        File.WriteAllText(Source, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Mode.View*", "ViewAll*", "--expect", "3", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Mode.View: Conflict with an existing identifier."));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(source));
    }

    private RefactoringCommand CreateCommand(bool summary = false)
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], summary, writer);
    }
}
