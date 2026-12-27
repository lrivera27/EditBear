using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.Generation.CreateClasses;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CreateClassesCommandTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-classes-");
    private readonly GenerationFactory factory = new();
    private readonly StringWriter output = new() { NewLine = "\n" };
    private readonly StringWriter error = new() { NewLine = "\n" };

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [Test]
    public void BareClassNamesPrintOnlyDeclarations()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);

        // Act
        var status = sut.Run(["First", "Second", "--abstract", "--internal"]);

        // Assert
        var text = output
            .ToString()
            .ReplaceLineEndings("\n");

        Assert.That(status, Is.Zero);
        Assert.That(text, Is.EqualTo("internal abstract class First\n{\n}\n\ninternal abstract class Second\n{\n}\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void GroupOptionsStayLocalAndTheSummaryCoversAllWrites()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        var first = Path.Combine(root.FullName, "First.cs");
        var second = Path.Combine(root.FullName, "Second.cs");

        // Act
        var status = sut.Run(["create-classes", root.FullName, "Models", "First", "--sealed", "--internal",
            "--next", root.FullName, "Example.Core", "Second", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(File.ReadAllText(first), Is.EqualTo("namespace Models;\n\ninternal sealed class First\n{\n}\n"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("namespace Example.Core;\n\npublic class Second\n{\n}\n"));
        Assert.That(output.ToString(), Does.Contain("created 2 classes. Verified 2 files"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void PreviewDoesNotCreateTheDestinationDirectory()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var destination = Path.Combine(root.FullName, "New Folder");

        // Act
        var status = sut.Run(["create-classes", destination, "Models", "Store", "--preview"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Does.StartWith("Would change "));
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(Directory.Exists(destination), Is.False);
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void ConflictingGroupsFailBeforeAnyWrite(string mode)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);

        // Act
        var status = sut.Run(["create-classes", root.FullName, "Models", "First", "Same",
            "--next", root.FullName, "Other", "Same", mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("Path affected by multiple steps: "));
        Assert.That(root.GetFileSystemInfos(), Is.Empty);
    }

    [TestCase("CON")]
    [TestCase("LPT1")]
    [Platform("Linux")]
    public void WindowsDeviceNamesAreOrdinaryClassFilesOnLinux(string name)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var file = Path.Combine(root.FullName, name + ".cs");

        // Act
        var status = sut.Run(["create-classes", root.FullName, "Models", name, "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(File.Exists(file), Is.True);
        Assert.That(output.ToString(), Does.Contain("Verified 1 written file"));
    }

    [TestCase("CON")]
    [TestCase("LPT1.data")]
    [Platform("Win")]
    public void WindowsDeviceFoldersStopTheBatchBeforeWriting(string name)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var path = Path.Combine(root.FullName, name);

        // Act
        var status = sut.Run(["create-classes", root.FullName, "Models", "First",
            "--next", path, "Other", "Second", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Windows reserved directory name"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(root.GetFileSystemInfos(), Is.Empty);
    }

    [TestCase("--next", "Usage: create-classes")]
    [TestCase("--unknown", "Unknown class option.")]
    [TestCase("--preview", "Usage: specify just one mode.")]
    [TestCase("Repeat", "Multiple class names refer to the same file.")]
    [TestCase("CON", "Windows reserved filename: CON", IncludePlatform = "Win")]
    public void RejectsTheWholeBatchWhenTheLastGroupIsInvalid(string token, string expected)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);

        // Act
        var status = sut.Run(["create-classes", root.FullName, "Models", "First",
            "--next", root.FullName, "Other", "Repeat", token, "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(expected));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(root.GetFileSystemInfos(), Is.Empty);
    }
}
