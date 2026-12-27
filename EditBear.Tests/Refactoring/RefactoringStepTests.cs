using System.Text;
using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class RefactoringStepTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-steps-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    private string ItemPath => Path.Combine(root.FullName, "Item.cs");

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [Test]
    public void NewFilesInheritEncodingThroughAPlannedSource()
    {
        // Arrange
        var sut = CreateCommand();
        var arguments = Path.Combine(root.FullName, "ReadArgs.cs");
        var contract = Path.Combine(root.FullName, "IReadArgs.cs");
        File.WriteAllText(ItemPath, "public class Item { public int Read(int a, int b) => a + b; }", Encoding.Unicode);

        // Act
        var exit = sut.Run(["refactor", "change-signature", "Item.Read", "--group", "1", "ReadArgs args",
            "--then", "extract-interface", "ReadArgs.cs", "IReadArgs.cs", "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllBytes(ItemPath)[..2], Is.EqualTo(new byte[] { 0xff, 0xfe }));
        Assert.That(File.ReadAllBytes(arguments)[..2], Is.EqualTo(new byte[] { 0xff, 0xfe }));
        Assert.That(File.ReadAllBytes(contract)[..2], Is.EqualTo(new byte[] { 0xff, 0xfe }));
        Assert.That(File.ReadAllText(arguments), Does.Contain("public class ReadArgs : IReadArgs"));
        Assert.That(File.ReadAllText(contract), Does.Contain("public interface IReadArgs"));
        Assert.That(output.ToString(), Does.Contain("Verified 3 files"));
    }

    [TestCase("IItem.cs")]
    [TestCase("IIt*.cs")]
    [TestCase("I?tem.cs")]
    public void SubsequentEditCanTargetAPlannedInterface(string path)
    {
        // Arrange
        var sut = CreateCommand();
        File.WriteAllText(ItemPath, "public class Item { public int Read() => 5; }");

        // Act
        var exit = sut.Run(["refactor", "extract-interface", "Item.cs", "IItem.cs",
            "--then", "edit", path, "--replace", "int Read()", "int  Read()", "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "IItem.cs")), Does.Contain("int  Read()"));
        Assert.That(output.ToString(), Does.Contain("Verified 2 files"));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void ChecksFinalFormattingBeforeWritingAnyStep(string mode)
    {
        // Arrange
        var sut = CreateCommand();
        var original = "class Item { int Read() {\n    return 1;\n} }";
        File.WriteAllText(ItemPath, original);

        // Act
        var exit = sut.Run(["refactor", "rename", "Item.Read", "Load",
            "--then", "edit", "--check-format", "Item.cs", "--replace", "return 1;", "\n    return 2;",
            "--root", root.FullName, mode]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("blank line at block boundary. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(ItemPath), Is.EqualTo(original));
    }

    [Test]
    public void FinalFormattingCheckAllowsAnIntermediateGapRepairedByTheNextEdit()
    {
        // Arrange
        var sut = CreateCommand();
        File.WriteAllText(ItemPath, "class Item { int Read() {\n    return 1;\n} }");

        // Act
        var exit = sut.Run(["refactor", "edit", "--check-format", "Item.cs", "--replace", "return 1;", "\n    return 2;",
            "--then", "edit", "Item.cs", "--replace", "\n    return 2;", "return 3;",
            "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(ItemPath), Is.EqualTo("class Item { int Read() {\n    return 3;\n} }"));
    }

    [Test]
    public void ChecksOnlyTheFilesSelectedByTheFormattingOption()
    {
        // Arrange
        var sut = CreateCommand();
        var other = Path.Combine(root.FullName, "Other.cs");
        File.WriteAllText(ItemPath, "class Item { int Read() => 1; }");
        File.WriteAllText(other, "class Other { int Read() {\n    return 1;\n} }");

        // Act
        var exit = sut.Run(["refactor", "edit", "--check-format", "Item.cs", "--replace", "1", "2",
            "--then", "edit", "Other.cs", "--replace", "return 1;", "\n    return 2;",
            "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(ItemPath), Is.EqualTo("class Item { int Read() => 2; }"));
        Assert.That(File.ReadAllText(other), Is.EqualTo("class Other { int Read() {\n    \n    return 2;\n} }"));
    }

    [Test]
    [Platform("Win")]
    public void LateWriteFailureReportsTheVerifiedFileAndStopsBeforeTheNextCaller()
    {
        // Arrange
        var sut = CreateCommand();
        var caller = Path.Combine(root.FullName, "Later.cs");
        var pending = Path.Combine(root.FullName, "Pending.cs");
        File.WriteAllText(ItemPath, "class Item { public static int Read() => 5; }");
        File.WriteAllText(caller, "class Later { int Go() => Item.Read(); }");
        File.WriteAllText(pending, "class Pending { int Go() => Item.Read(); }");
        using var handle = File.Open(caller, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var exit = sut.Run(["rename", "Item.Read", "Load", "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"), Is.EqualTo("Verified Item.cs\nWrite failed Later.cs\n"));
        Assert.That(error.ToString(), Is.Not.Empty);
        Assert.That(File.ReadAllText(ItemPath), Does.Contain("int Load()"));
        Assert.That(File.ReadAllText(caller), Does.Contain("Item.Read()"));
        Assert.That(File.ReadAllText(pending), Does.Contain("Item.Read()"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    private RefactoringCommand CreateCommand()
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], true, writer);
    }
}
