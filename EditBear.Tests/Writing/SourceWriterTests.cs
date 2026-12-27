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
        var result = sut.Apply([create, conflict]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .Contains("already exists"));
        Assert.That(result, Has.Property("HasPartialResult").False);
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
    public void StaleIndependentTargetStopsTheBatchBeforeAnyFileIsStaged()
    {
        // Arrange
        var sut = new SourceWriter();
        var first = Path.Combine(folder.FullName, "First.cs");
        var second = Path.Combine(folder.FullName, "Second.cs");
        File.WriteAllText(first, "unchanged");
        File.WriteAllText(second, "before");
        var update = new SourceChange { Path = first, Original = sut.Read(first), Text = "updated" };
        var stale = new SourceChange { Path = second, Original = sut.Read(second), Text = "proposed" };
        File.WriteAllText(second, "intervening save");

        // Act
        var result = sut.ApplyIndependent([update, stale]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Source changed since planning"));
        Assert.That(result, Has.Property("HasPartialResult").False);
        Assert.That(File.ReadAllText(first), Is.EqualTo("unchanged"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("intervening save"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    [Platform("Win")]
    public void DeviceAndOrdinaryPathsCannotReplaceOneFileTwice()
    {
        // Arrange
        var sut = new SourceWriter();
        var path = Path.Combine(folder.FullName, "Shared.cs");
        File.WriteAllText(path, "original");
        var first = new SourceChange { Path = path, Original = "original", Text = "first" };
        var second = new SourceChange { Path = @"\\?\" + path, Original = "original", Text = "second" };

        // Act
        var result = sut.ApplyIndependent([first, second]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Duplicate target"));
        Assert.That(result, Has.Property("HasPartialResult").False);
        Assert.That(File.ReadAllText(path), Is.EqualTo("original"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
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
        var result = sut.Apply([replace, create]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<List<WriteOutcome>>.Failure>());
        Assert.That(result, Has
            .Property("PartialResult")
            .Matches<List<WriteOutcome>>(items => items is [{ Replaced: false, Error: not null }] && items[0].Path == locked));
        Assert.That(File.ReadAllText(locked), Is.EqualTo("original"));
        Assert.That(File.Exists(other), Is.False);
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void RejectsWritingAFileThatAnotherChangeReliesOn()
    {
        // Arrange
        var sut = new SourceWriter();
        var first = Path.Combine(folder.FullName, "First.cs");
        var second = Path.Combine(folder.FullName, "Second.cs");
        File.WriteAllText(first, "original");
        var update = new SourceChange { Path = first, Original = "original", Text = "changed" };
        var input = new Dictionary<string, string> { [first] = "original" };
        var create = new SourceChange { Path = second, Text = "dependent", RequiredFiles = input };

        // Act
        var written = sut.Apply([update, create]);

        // Assert
        Assert.That(written, Has
            .Property("Error")
            .StartsWith("A required file is also a write target"));
        Assert.That(written, Has.Property("HasPartialResult").False);
        Assert.That(File.ReadAllText(first), Is.EqualTo("original"));
        Assert.That(File.Exists(second), Is.False);
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    [Platform("Linux")]
    public void ReusedFileMovedBehindALinkStopsTheBatch()
    {
        // Arrange
        var sut = new SourceWriter();
        var source = Path.Combine(folder.FullName, "Source.cs");
        var types = Path.Combine(folder.FullName, "Types");
        var other = Path.Combine(folder.FullName, "Other");
        var reused = Path.Combine(types, "A.cs");
        Directory.CreateDirectory(types);
        File.WriteAllText(source, "enum A {}");
        File.WriteAllText(reused, "enum A {}");
        var required = new Dictionary<string, string> { [reused] = "enum A {}" };
        var change = new SourceChange { Path = source, Original = "enum A {}", Text = "", RequiredFiles = required };
        Directory.Move(types, other);
        Directory.CreateSymbolicLink(types, other);

        // Act
        var result = sut.Apply([change]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .Contains("linked directory"));
        Assert.That(result, Has.Property("HasPartialResult").False);
        Assert.That(File.ReadAllText(source), Is.EqualTo("enum A {}"));
        Assert.That(File.ReadAllText(reused), Is.EqualTo("enum A {}"));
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
        var result = sut.Apply([change]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Source changed since planning"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("before"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }
}
