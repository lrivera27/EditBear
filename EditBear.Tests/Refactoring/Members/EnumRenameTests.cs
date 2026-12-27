using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.Members;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class EnumRenameTests
{
    private const string Colors = "namespace Paint; public enum Color : byte { Red = 1, Blue = 2, Violet = Red | Blue }";
    private const string Palette = """
        using static Paint.Color;
        using Ink = Paint.Color;
        enum Light { Red }
        class Palette
        {
            Ink Mix(Ink color) => color switch { Ink.Red => Blue, _ => Red };
            string Label() => nameof(Ink.Red) + "Red" + Light.Red;
        }
        """;
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private string Declaration => Path.Combine(folder.FullName, "Color.cs");
    private string Caller => Path.Combine(folder.FullName, "Palette.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Declaration, Colors);
        File.WriteAllText(Caller, Palette);
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void RenamesTheConstantAndOnlyItsBoundUses()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Paint.Color.Red", "Crimson", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Declaration), Is.EqualTo(
            "namespace Paint; public enum Color : byte { Crimson = 1, Blue = 2, Violet = Crimson | Blue }"));
        Assert.That(File.ReadAllText(Caller), Is.EqualTo("""
            using static Paint.Color;
            using Ink = Paint.Color;
            enum Light { Red }
            class Palette
            {
                Ink Mix(Ink color) => color switch { Ink.Crimson => Blue, _ => Crimson };
                string Label() => nameof(Ink.Crimson) + "Red" + Light.Red;
            }
            """));
    }

    [Test]
    public void PreviewCountsBoundUsesWithoutWriting()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Color.Red", "Crimson", "--root", folder.FullName, "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("declarations: 1, call sites: 0, other uses: 4"));
        Assert.That(File.ReadAllText(Declaration), Is.EqualTo(Colors));
        Assert.That(File.ReadAllText(Caller), Is.EqualTo(Palette));
    }

    [Test]
    public void RenamesMatchingConstantsInOnePass()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Color.*", "Ink*", "--expect", "3", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Declaration), Is.EqualTo(
            "namespace Paint; public enum Color : byte { InkRed = 1, InkBlue = 2, InkViolet = InkRed | InkBlue }"));
        Assert.That(File.ReadAllText(Caller), Does.Contain("Ink.InkRed => InkBlue, _ => InkRed"));
    }

    [Test]
    public void RejectsAConflictingConstantBeforeChangingAnyFiles()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Color.Red", "Blue", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Conflict with an existing identifier. No files written."));
        Assert.That(File.ReadAllText(Declaration), Is.EqualTo(Colors));
        Assert.That(File.ReadAllText(Caller), Is.EqualTo(Palette));
    }

    [Test]
    public void RejectsAConstantPatternThatWouldBecomeADiscard()
    {
        // Arrange
        var code = "using static Paint.Color; class PaintBox { bool IsRed(Paint.Color c) => c switch { Red => true }; }";
        File.WriteAllText(Caller, code);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Color.Red", "_", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("change binding").And.Contain("Palette.cs:1 for Red. No files written."));
        Assert.That(File.ReadAllText(Declaration), Is.EqualTo(Colors));
        Assert.That(File.ReadAllText(Caller), Is.EqualTo(code));
    }

    [Test]
    public void TreatsMethodNamesAsOrdinaryEnumConstants()
    {
        // Arrange
        File.WriteAllText(Caller, "enum Operation { Dispose }");
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Operation.Dispose", "GetEnumerator", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Caller), Is.EqualTo("enum Operation { GetEnumerator }"));
    }

    [Test]
    public void AnUnrelatedMissingBaseDoesNotBlockAQualifiedEnumUse()
    {
        // Arrange
        var source = "class Other : Missing { } class Swatch { Paint.Color Value => Paint.Color.Red; }";
        File.WriteAllText(Caller, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Color.Red", "Crimson", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Caller), Does.Contain("Paint.Color.Crimson"));
    }

    [Test]
    public void ATypeNameCouldBeInheritedFromAnUnresolvedBase()
    {
        // Arrange
        var source = "using Paint; class Swatch : Missing { int Value => (int)Color.Red; }";
        File.WriteAllText(Caller, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Paint.Color.Red", "Crimson", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("unresolved").And.Contain("No files written."));
        Assert.That(File.ReadAllText(Caller), Is.EqualTo(source));
        Assert.That(File.ReadAllText(Declaration), Is.EqualTo(Colors));
    }

    [Test]
    public void GlobalQualificationBypassesInheritedTypeNames()
    {
        // Arrange
        var source = "class Swatch : Missing { int Value => (int)global::Paint.Color.Red; }";
        File.WriteAllText(Caller, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Paint.Color.Red", "Crimson", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Caller), Does.Contain("global::Paint.Color.Crimson"));
    }

    [Test]
    public void AnUnqualifiedUseCannotBypassAnUnknownBase()
    {
        // Arrange
        var source = "using static Paint.Color; class Swatch : Missing { Paint.Color Value => Red; }";
        File.WriteAllText(Caller, source);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["rename", "Color.Red", "Crimson", "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("unresolved").And.Contain("No files written."));
        Assert.That(File.ReadAllText(Caller), Is.EqualTo(source));
        Assert.That(File.ReadAllText(Declaration), Is.EqualTo(Colors));
    }

    private RefactoringCommand CreateCommand()
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], false, writer);
    }
}
