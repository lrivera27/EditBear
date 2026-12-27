using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.Generation.ExtractTypes;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ExtractTypesCommandTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-extract-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new() { NewLine = "\n" };
    private readonly GenerationFactory factory = new();
    private string? linkedDirectory;

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();

        if (linkedDirectory != null)
            Directory.Delete(linkedDirectory);

        root.Delete(recursive: true);
    }

    [TestCase("--all", "Supply one or more .cs sources.\n")]
    [TestCase("A.cs", "Supply at least one type per source.\n")]
    [TestCase("A.vb", "Expected a .cs source.\n")]
    public void RejectsInvalidArgumentsBeforeReadingFiles(string argument, string message)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);

        // Act
        var status = sut.Run(["extract-types", argument, "--preview"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.EqualTo(message));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void FileLocalDelegateRejectsTheEntireBatch(string mode)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var first = Path.Combine(root.FullName, "First.cs");
        var source = Path.Combine(root.FullName, "A.cs");
        var original = """
            namespace Example;
            file delegate int GetNumber();
            class B { public int Read() { GetNumber get = () => 1; return get(); } }
            """;
        File.WriteAllText(first, "namespace Example; class Other {}");
        File.WriteAllText(source, original);

        // Act
        var status = sut.Run(["extract-types", first, "Other", source, "B", mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.EqualTo("Cannot split a source containing file-local types.\n"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("namespace Example; class Other {}"));
        Assert.That(File.ReadAllText(source), Is.EqualTo(original));
        Assert.That(Directory.GetFileSystemEntries(root.FullName), Is.EquivalentTo(new[] { first, source }));
    }

    [Test]
    public void MovesOnlyTheNamedClassWithAnOrdinaryDelegate()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var path = Path.Combine(root.FullName, "A.cs");
        File.WriteAllText(path, "namespace Example;\ndelegate int GetNumber();\nclass B { public GetNumber? Number; }\nclass C {}\n");

        // Act
        var status = sut.Run(["extract-types", path, "B", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Contain("Verified 2 written files against the plan."));
        Assert.That(File.ReadAllText(path), Is.EqualTo("namespace Example;\ndelegate int GetNumber();\nclass C {}\n"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "B.cs")),
            Is.EqualTo("namespace Example;\nclass B { public GetNumber? Number; }\n"));
    }

    [Test]
    [Platform("Win")]
    public void BlockedReplacementStopsTheEntireExtractionBeforeWriting()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        var first = Path.Combine(root.FullName, "First.cs");
        var second = Path.Combine(root.FullName, "Second.cs");
        File.WriteAllText(first, "namespace Demo;\nclass First { }\nclass Apple { }\n");
        File.WriteAllText(second, "namespace Demo;\nclass Second { }\nclass Pear { }\n");
        using var handle = File.Open(second, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var status = sut.Run(["extract-types", first, "Apple", second, "Pear", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain(second));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(first), Is.EqualTo("namespace Demo;\nclass First { }\nclass Apple { }\n"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("namespace Demo;\nclass Second { }\nclass Pear { }\n"));
        Assert.That(File.Exists(Path.Combine(root.FullName, "Apple.cs")), Is.False);
        Assert.That(File.Exists(Path.Combine(root.FullName, "Pear.cs")), Is.False);
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void PreviewAllKeepsTheMatchingTypeAndLeavesTheSourceUntouched()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var path = Path.Combine(root.FullName, "A.cs");
        var original = "namespace Example;\nclass A {}\nrecord B();\n";
        File.WriteAllText(path, original);

        // Act
        var status = sut.Run(["extract-types", "--all", path, "--preview"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Contain("Would change").And.Contain("B.cs"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        Assert.That(Directory.GetFileSystemEntries(root.FullName), Is.EqualTo(new[] { path }));
    }

    [Test]
    public void AnEarlierDestinationConflictWinsOverAnUnreadableSource()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var first = Path.Combine(root.FullName, "First.cs");
        var destination = Path.Combine(root.FullName, "B.cs");
        var missing = Path.Combine(root.FullName, "Missing.cs");
        File.WriteAllText(first, "namespace Example;\nclass B {}\n");
        File.WriteAllText(destination, "namespace Other;\nclass B {}\n");

        // Act
        var status = sut.Run(["extract-types", first, "B", missing, "C", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain(destination).And.EndWith("conflicts with the requested extraction.\n"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("namespace Example;\nclass B {}\n"));
        Assert.That(File.ReadAllText(destination), Is.EqualTo("namespace Other;\nclass B {}\n"));
    }

    [Test]
    public void AllKeepsEachMatchingTypeAndOmitsGlobalUsingsAndAssemblyAttributesFromDestinations()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var first = Path.Combine(root.FullName, "First.cs");
        var second = Path.Combine(root.FullName, "Second.cs");
        File.WriteAllText(first, "global using System;\nusing Example;\n[assembly: Marker]\nnamespace App;\nclass First {}\nrecord B();\n");
        File.WriteAllText(second, "namespace App;\nclass C {}\nrecord Second();\nenum E {}\n");

        // Act
        var status = sut.Run(["extract-types", "--all", first, second, "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(first), Is.EqualTo("global using System;\nusing Example;\n[assembly: Marker]\nnamespace App;\nclass First {}\n"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("namespace App;\nrecord Second();\nenum E {}\n"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "B.cs")), Is.EqualTo("using Example;\nnamespace App;\nrecord B();\n"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "C.cs")), Is.EqualTo("namespace App;\nclass C {}\n"));
    }

    [Test]
    public void NamedExtractionReusesIdenticalDestinationsAndRemovesDeclarationsInSourceOrder()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var source = Path.Combine(root.FullName, "First.cs");
        var reused = Path.Combine(root.FullName, "B.cs");
        File.WriteAllText(source, "namespace App;\nclass B {}\nclass First {}\nrecord C();\n");
        File.WriteAllText(reused, "namespace App;\nclass B {}\n");

        // Act
        var status = sut.Run(["extract-types", source, "C", "B", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Contain("Verified 2 written files").And.Not.Contain("B.cs"));
        Assert.That(File.ReadAllText(source), Is.EqualTo("namespace App;\nclass First {}\n"));
        Assert.That(File.ReadAllText(reused), Is.EqualTo("namespace App;\nclass B {}\n"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "C.cs")), Is.EqualTo("namespace App;\nrecord C();\n"));
    }

    [Test]
    public void TwoSourcesCannotReuseTheSameExistingDestination()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var first = Path.Combine(root.FullName, "First.cs");
        var second = Path.Combine(root.FullName, "Second.cs");
        var destination = Path.Combine(root.FullName, "B.cs");
        var original = "namespace App;\nclass B {}\n";
        File.WriteAllText(first, original);
        File.WriteAllText(second, original);
        File.WriteAllText(destination, original);

        // Act
        var status = sut.Run(["extract-types", first, "B", second, "B", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain(destination).And.EndWith("conflicts with the requested extraction.\n"));
        Assert.That(File.ReadAllText(first), Is.EqualTo(original));
        Assert.That(File.ReadAllText(second), Is.EqualTo(original));
        Assert.That(File.ReadAllText(destination), Is.EqualTo(original));
    }

    [Test]
    public void EnumGroupsPreserveSourceBlankLinesAndUseEachFilesNewline()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var first = Path.Combine(root.FullName, "First.cs");
        var second = Path.Combine(root.FullName, "Second.cs");
        File.WriteAllText(first, "namespace App;\r\nclass First {}\r\n\r\n/// One\r\nenum A {}\r\n");
        File.WriteAllText(second, "namespace App;\nenum B {}\nclass Second {}\n");

        // Act
        var status = sut.Run(["extract-enums", first, "A", second, "B", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(first), Is.EqualTo("namespace App;\r\nclass First {}\r\n\r\n"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("namespace App;\nclass Second {}\n"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "Types", "A.cs")),
            Is.EqualTo("namespace App;\r\n\r\n/// One\r\nenum A {}\r\n"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "Types", "B.cs")), Is.EqualTo("namespace App;\n\nenum B {}\n"));
    }

    [TestCase("--apply")]
    [TestCase("--preview")]
    [Platform("Linux")]
    public void LinkedTypesFolderCannotMakeAnEnumItsOwnDestination(string mode)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var source = Path.Combine(root.FullName, "A.cs");
        var types = Path.Combine(root.FullName, "Types");
        File.WriteAllText(source, "namespace Demo;\n\nenum A {}\n");
        Directory.CreateSymbolicLink(types, root.FullName);
        linkedDirectory = types;

        // Act
        var status = sut.Run(["extract-enums", source, "A", mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("linked directory").And.Contain(types));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(source), Is.EqualTo("namespace Demo;\n\nenum A {}\n"));
    }

    [TestCase("Types")]
    [TestCase("types")]
    public void EnumAlreadyInItsDestinationCannotBeMovedIntoANestedTypesFolder(string folder)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var types = root.CreateSubdirectory(folder);
        var path = Path.Combine(types.FullName, "State.cs");
        File.WriteAllText(path, "namespace App;\n\nenum State {}\n");

        // Act
        var status = sut.Run(["extract-enums", path, "State", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("conflicts with the requested extraction"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo("namespace App;\n\nenum State {}\n"));
        Assert.That(types.GetDirectories(), Is.Empty);
    }

    [TestCase("namespace App;\nenum A {}\nenum B {}", "namespace App;\n\nenum B {}\n")]
    [TestCase("namespace App;\r\nenum A {}\r\nenum B {}  \r\n", "namespace App;\r\n\r\nenum B {}\r\n")]
    public void ResumedEnumExtractionListsEveryPathInOrderAndCountsOnlyWrites(string original, string reused)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var types = root.CreateSubdirectory("Types");
        var path = Path.Combine(types.FullName, "All.cs");
        var first = Path.Combine(types.FullName, "B.cs");
        var second = Path.Combine(types.FullName, "A.cs");
        File.WriteAllText(path, original);
        File.WriteAllText(first, reused);

        // Act
        var status = sut.Run(["extract-enums", path, "B", "A"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(error.ToString(), Is.Empty);
        var lines = output
            .ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines, Is.EqualTo(new List<string> { first, second, "Verified 2 written files against the plan." }));
        Assert.That(File.ReadAllText(first), Is.EqualTo(reused));
        Assert.That(File.ReadAllText(second), Does.Contain("enum A {}"));
        Assert.That(File.ReadAllText(path), Does.Not.Contain("enum"));
        Assert.That(types.GetDirectories(), Is.Empty);
    }

    [Test]
    public void SingleSourceEnumExtractionStillAppliesWithoutAMode()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var path = Path.Combine(root.FullName, "A.cs");
        var destination = Path.Combine(root.FullName, "Types", "Status.cs");
        File.WriteAllText(path, "namespace Example;\nclass A {}\nenum Status { Open }\n");

        // Act
        var status = sut.Run(["extract-enums", path, "Status"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.StartWith(destination));
        Assert.That(File.ReadAllText(path), Is.EqualTo("namespace Example;\nclass A {}\n"));
        Assert.That(File.ReadAllText(destination), Is.EqualTo("namespace Example;\n\nenum Status { Open }\n"));
    }
}
