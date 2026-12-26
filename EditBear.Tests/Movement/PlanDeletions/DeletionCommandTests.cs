using EditBear.Movement;
using NUnit.Framework;

namespace EditBear.Tests.Movement.PlanDeletions;

[NonParallelizable]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DeletionCommandTests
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

    [TestCase("A.cs", "Duplicate source 'A.cs'.")]
    [TestCase("invalid.txt", "Invalid source path 'invalid.txt'.")]
    [TestCase("Missing.vb", "Choose a regular source file.")]
    public void InvalidLaterSourcePreservesTheBatch(string second, string message)
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("A.cs", "class A {}");
        File.WriteAllText("B.vb", "Class B\nEnd Class");

        // Act
        var status = sut.Run(["delete-files", "A.cs", second, "B.vb", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith(message));
        Assert.That(File.ReadAllText("A.cs"), Is.EqualTo("class A {}"));
        Assert.That(File.ReadAllText("B.vb"), Is.EqualTo("Class B\nEnd Class"));
    }

    [Test]
    public void PreviewListsEveryDeletionInArgumentOrder()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("A.cs", "class A {}");
        File.WriteAllText("B.vb", "Class B\nEnd Class");

        // Act
        var status = sut.Run(["delete-files", "B.vb", "A.cs", "--preview"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"), Is.EqualTo("Would delete B.vb\nWould delete A.cs\n"));
        Assert.That(File.Exists("A.cs"), Is.True);
        Assert.That(File.Exists("B.vb"), Is.True);
    }

    [Test]
    [Platform("Win")]
    public void LateDeletionFailureReportsOnlyVerifiedRemovals()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("A.cs", "class A {}");
        File.WriteAllText("B.cs", "class B {}");
        File.WriteAllText("C.cs", "class C {}");
        using var handle = File.Open("B.cs", FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var status = sut.Run(["delete-files", "A.cs", "B.cs", "C.cs", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"), Is.EqualTo("Deleted A.cs\n"));
        Assert.That(error.ToString(), Does.Contain("B.cs"));
        Assert.That(File.Exists("A.cs"), Is.False);
        Assert.That(File.ReadAllText("B.cs"), Is.EqualTo("class B {}"));
        Assert.That(File.ReadAllText("C.cs"), Is.EqualTo("class C {}"));
    }

    [Test]
    [Platform("Win")]
    public void FailedMoveRemovalReportsTheVerifiedCopy()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("A.cs", "class A {}");
        using var handle = File.Open("A.cs", FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var status = sut.Run(["move-file", "A.cs", "B.cs", "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"), Is.EqualTo("Verified B.cs\n"));
        Assert.That(error.ToString(), Does.Contain("A.cs"));
        Assert.That(File.ReadAllText("A.cs"), Is.EqualTo("class A {}"));
        Assert.That(File.ReadAllText("B.cs"), Is.EqualTo("class A {}"));
    }

    [Test]
    public void ApplyReportsVerifiedRemovals()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        File.WriteAllText("A.cs", "class A {}");
        File.WriteAllText("B.vb", "Class B\nEnd Class");

        // Act
        var status = sut.Run(["delete-files", "A.cs", "B.vb", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(output
            .ToString()
            .ReplaceLineEndings("\n"),
            Is.EqualTo("Deleted A.cs\nDeleted B.vb\nVerified removal of 2 files.\n"));
        Assert.That(File.Exists("A.cs"), Is.False);
        Assert.That(File.Exists("B.vb"), Is.False);
    }
}
