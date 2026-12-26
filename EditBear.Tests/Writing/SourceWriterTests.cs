using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SourceWriterTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [TestCase("Item.cs")]
    [TestCase("Item.vb")]
    public void ExistingDestinationStopsBatchBeforeFirstWrite(string name)
    {
        // Arrange
        var sut = new SourceWriter();
        var first = Path.Combine(folder.FullName, "First.cs");
        var existing = Path.Combine(folder.FullName, name);
        File.WriteAllText(existing, "existing");
        var create = new SourceChange { Path = first, Text = "first" };
        var conflict = new SourceChange { Path = existing, Text = "replacement" };

        // Act
        var error = sut.Apply([create, conflict]);

        // Assert
        Assert.That(error, Does.Contain("already exists"));
        Assert.That(File.Exists(first), Is.False);
        Assert.That(File.ReadAllText(existing), Is.EqualTo("existing"));
    }

    [Test]
    public void PreflightFailureLeavesAllIndependentFilesUntouched()
    {
        // Arrange
        var sut = new SourceWriter();
        var path = Path.Combine(folder.FullName, "First.cs");
        var first = new SourceChange { Path = path, Text = "first" };
        var duplicate = new SourceChange { Path = path, Text = "second" };

        // Act
        var result = sut.ApplyIndependent([first, duplicate]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Duplicate target"));
        Assert.That(result, Has.Property("HasPartialResult").False);
        Assert.That(folder.GetFiles(), Is.Empty);
    }

    [Test]
    [Platform("Win")]
    public void LateSharingViolationReportsEveryIndependentOutcomeInOrder()
    {
        // Arrange
        var sut = new SourceWriter();
        var locked = Path.Combine(folder.FullName, "Locked.cs");
        var other = Path.Combine(folder.FullName, "Other.cs");
        File.WriteAllText(locked, "original");
        using var handle = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.Read);
        var replace = new SourceChange { Path = locked, Original = sut.Read(locked), Text = "updated" };
        var create = new SourceChange { Path = other, Text = "created" };

        // Act
        var result = sut.ApplyIndependent([replace, create]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<List<WriteOutcome>>.Failure>());
        Assert.That(result, Has
            .Property("PartialResult")
            .Matches<List<WriteOutcome>>(items => items is
            [
                { Replaced: false, Error: not null },
                { Replaced: true, Error: null }
            ] && items[0].Path == locked && items[1].Path == other));
        Assert.That(File.ReadAllText(locked), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(other), Is.EqualTo("created"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    [Platform("Win")]
    public void DependentWritesStopAtALateSharingViolation()
    {
        // Arrange
        var sut = new SourceWriter();
        var locked = Path.Combine(folder.FullName, "Locked.cs");
        var other = Path.Combine(folder.FullName, "Other.cs");
        File.WriteAllText(locked, "original");
        using var handle = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.Read);
        var replace = new SourceChange { Path = locked, Original = sut.Read(locked), Text = "updated" };
        var create = new SourceChange { Path = other, Text = "created" };

        // Act
        var error = sut.Apply([replace, create]);

        // Assert
        Assert.That(error, Is.Not.Null);
        Assert.That(File.ReadAllText(locked), Is.EqualTo("original"));
        Assert.That(File.Exists(other), Is.False);
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void IdenticalTextWithADifferentByteOrderMarkIsAConflict()
    {
        // Arrange
        var sut = new SourceWriter();
        var path = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllText(path, "before");
        var change = new SourceChange { Path = path, Original = sut.Read(path), Text = "after" };
        File.WriteAllText(path, "before", System.Text.Encoding.Unicode);

        // Act
        var error = sut.Apply([change]);

        // Assert
        Assert.That(error, Does.StartWith("Source changed since planning"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("before"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }
}
