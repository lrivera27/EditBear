using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.Generation.ExtractTypes;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ExtractTypesCommandTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-extract-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly GenerationFactory factory = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [TestCase("--all", "Supply one or more .cs sources.")]
    [TestCase("A.cs", "Supply at least one type per source.")]
    [TestCase("A.vb", "Expected a .cs source.")]
    public void RejectsInvalidArgumentsBeforeReadingFiles(string argument, string message)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);

        // Act
        var status = sut.Run(["extract-types", argument, "--preview"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.EqualTo($"{message}{Environment.NewLine}"));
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
        Assert.That(error.ToString(), Is.EqualTo($"Cannot split a source containing file-local types.{Environment.NewLine}"));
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
