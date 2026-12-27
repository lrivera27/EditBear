using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.Members;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class MemberChangeTests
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

    [Test]
    public void RenameThenChangeSignatureFollowsTheContractAndUpdatesArgumentsByOrdinal()
    {
        // Arrange
        File.WriteAllText(Source, """
            interface IItem { int Read(int count); }
            class Item : IItem { public virtual int Read(int x) => x; }
            class Child : Item { public override int Read(int n) => n; int Go(IItem item) => item.Read(count: 1) + Read(1); }
            """);
        var sut = CreateCommand(summary: true);

        // Act
        var exit = sut.Run(["refactor", "rename", "Item.Read", "Fetch", "--then",
            "change-signature", "IItem.Fetch(int)", "--rename", "count", "total", "--replace-argument", "1", "1", "9",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("""
            interface IItem { int Fetch(int total); }
            class Item : IItem { public virtual int Fetch(int total) => total; }
            class Child : Item { public override int Fetch(int total) => total; int Go(IItem item) => item.Fetch(total: 9) + Fetch(9); }
            """));
        Assert.That(output.ToString(), Does.Contain("Scope includes IItem callers."));
        Assert.That(output.ToString(), Does.Contain("renamed Item.Read(int) to Fetch (3 declarations, 2 calls), then updated 2 calls to IItem.Fetch and renamed parameter count to total, 2 literal replacements. Verified 1 file"));
    }

    [Test]
    public void ChangeCallsMatchesBoundPositionsAndIgnoresOtherOverloads()
    {
        // Arrange
        File.WriteAllText(Source, """
            class Item
            {
                int Read(int x, int y) => x + y;
                int Read(int x) => x;
                int Go() => Read(y: 1, x: 1) + Read(1, 2) + Read(3, 1) + Read(1);
            }
            """);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-calls", "Item.Read(int,int)", "--argument", "1", "--replace", "1", "5",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Planned declarations: 0, call sites: 2, replaced arguments: 2."));
        Assert.That(File.ReadAllText(Source), Does.Contain("Read(y: 1, x: 5) + Read(5, 2) + Read(3, 1) + Read(1)"));
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("first")]
    public void InvalidArgumentPositionsFailBeforeLookingUpTheMember(string position)
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-calls", "Missing.Read(int)", "--argument", position, "--replace", "1", "5",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Invalid refactoring. Use COMMAND --help for its arguments."));
        Assert.That(output.ToString(), Is.Empty);
    }

    [Test]
    public void ReorderingNamesArgumentsWithoutChangingEvaluationOrder()
    {
        // Arrange
        File.WriteAllText(Source, "class Item { int Read(int x, int y) => x - y; int Go(int i) => Read(i++, i++); }");
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Read(int,int)", "--reorder", "y,x", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Item { int Read(int y, int x) => x - y; int Go(int i) => Read(x: i++, y: i++); }"));
    }

    [TestCase("Item.Read(int,int,int)", "int x, int y, int z", "1, 2, 3", "x", "class Item { int Read(int y, int z) => 4; int Go() => Read(2, 3); }")]
    [TestCase("Item.Read(int,int,int)", "int x, int y, int z", "1, 2, 3", "y", "class Item { int Read(int x, int z) => 4; int Go() => Read(1, 3); }")]
    [TestCase("Item.Read(int,int,int)", "int x, int y, int z", "1, 2, 3", "z", "class Item { int Read(int x, int y) => 4; int Go() => Read(1, 2); }")]
    [TestCase("Item.Read(int)", "int x", "1", "x", "class Item { int Read() => 4; int Go() => Read(); }")]
    public void RemovingAParameterKeepsTheOtherParametersAndArguments(
        string selector,
        string parameters,
        string arguments,
        string removed,
        string expected)
    {
        // Arrange
        var source = $"class Item {{ int Read({parameters}) => 4; int Go() => Read({arguments}); }}";
        File.WriteAllText(Source, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", selector, "--remove", removed, "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo(expected));
    }

    [Test]
    public void RemovingASideEffectingArgumentLeavesTheDeclarationAndAllCallsUnchanged()
    {
        // Arrange
        var original = "class Item { int Read(int x, int y) => x; int Go(int i) => Read(1, 2) + Read(1, i++); }";
        File.WriteAllText(Source, original);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Read(int,int)", "--remove", "y", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Cannot remove an argument with possible side effects. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }

    [Test]
    public void TypeRenameIncludesConstructorsDestructorsAndObjectCreation()
    {
        // Arrange
        File.WriteAllText(Source, "class Item { Item() {} ~Item() {} static Item Build() => new Item(); }");
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Item", "Entry", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Planned declarations: 3, call sites: 0, other uses: 2."));
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Entry { Entry() {} ~Entry() {} static Entry Build() => new Entry(); }"));
    }

    [Test]
    public void RenameRejectsAUseWhoseBindingWouldChange()
    {
        // Arrange
        var original = "class Item { int value; int Read(int current) => value + current; }";
        File.WriteAllText(Source, original);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Item.value", "current", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("This would change binding at").And.Contain("for value. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }

    private RefactoringCommand CreateCommand(bool summary = false)
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], summary, writer);
    }
}
