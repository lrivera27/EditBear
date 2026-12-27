using System.Text;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class IndependentBatchTests
{
    private const int FileCount = 80;
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private readonly SourceWriter sut = new();
    private List<SourceChange> changes = [];

    [SetUp]
    public void SetUp()
    {
        changes = Enumerable
            .Range(0, FileCount)
            .Select(Prepare)
            .ToList();
    }

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ReceiptFollowsInputOrder()
    {
        // Arrange
        var reversed = changes
            .AsEnumerable()
            .Reverse()
            .ToList();

        // Act
        var result = sut.ApplyIndependent(reversed);

        // Assert
        var success = result as Result<List<WriteOutcome>>.Success;
        Assert.That(success?.Value, Has.Count.EqualTo(FileCount));
        Assert.That(success?.Value, Has.All.Property("Replaced").True);
        Assert.That(success?.Value[0].Path, Does.EndWith("File79.cs"));
        Assert.That(success?.Value[1].Path, Does.EndWith("File78.cs"));
        Assert.That(success?.Value[^1].Path, Does.EndWith("File0.cs"));
        Assert.That(File.ReadAllText(changes[0].Path), Is.EqualTo("edited 0"));
        Assert.That(File.ReadAllText(changes[^1].Path), Is.EqualTo("edited 79"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void LastReplacementKeepsItsOwnEncodingAndByteCount()
    {
        // Arrange
        var path = Path.Combine(root.FullName, "Last.cs");
        File.WriteAllText(path, "first", Encoding.BigEndianUnicode);
        var original = sut.Read(path);
        changes.Add(new SourceChange { Path = path, Original = original, Text = "OK" });

        // Act
        var result = sut.ApplyIndependent(changes);

        // Assert
        var success = result as Result<List<WriteOutcome>>.Success;
        Assert.That(success?.Value, Has.Count.EqualTo(81));
        Assert.That(success?.Value[^1].Replaced, Is.True);
        Assert.That(success?.Value[^1].Error, Is.Null);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(new byte[] { 0xfe, 0xff, 0, 79, 0, 75 }));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void EarlierByteChangeWinsOverLaterReadErrors()
    {
        // Arrange
        var encoding = new UTF8Encoding(true);
        File.WriteAllText(changes[3].Path, "original", encoding);
        File.Delete(changes[9].Path);
        File.Delete(changes[72].Path);

        // Act
        var result = sut.ApplyIndependent(changes);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Does.Contain("Source changed since planning").And.Contain("File3.cs"));
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllText(changes[0].Path), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(changes[^1].Path), Is.EqualTo("original"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void EarlierStaleInputWinsOverLaterDuplicate()
    {
        // Arrange
        File.WriteAllText(changes[7].Path, "intervening save");
        changes.Add(changes[1]);

        // Act
        var result = sut.ApplyIndependent(changes);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Does.Contain("Source changed since planning").And.Contain("File7.cs"));
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllText(changes[0].Path), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(changes[7].Path), Is.EqualTo("intervening save"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void EarlierDuplicateStopsChecksAtTheFirstUnclaimedFile()
    {
        // Arrange
        changes.Insert(4, changes[1]);
        File.Delete(changes[25].Path);

        // Act
        var result = sut.ApplyIndependent(changes);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Does.Contain("Duplicate target").And.Contain("File1.cs"));
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllText(changes[0].Path), Is.EqualTo("original"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    [Platform("Win")]
    public void LateSharingFailureKeepsSurroundingWriteOutcomes()
    {
        // Arrange
        using var handle = File.Open(changes[30].Path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var result = sut.ApplyIndependent(changes);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.PartialResult, Has.Count.EqualTo(FileCount));
        Assert.That(failure?.PartialResult?[29].Replaced, Is.True);
        Assert.That(failure?.PartialResult?[30].Replaced, Is.False);
        Assert.That(failure?.PartialResult?[30].Error, Is.Not.Empty);
        Assert.That(failure?.PartialResult?[31].Replaced, Is.True);
        Assert.That(File.ReadAllText(changes[29].Path), Is.EqualTo("edited 29"));
        Assert.That(File.ReadAllText(changes[30].Path), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(changes[31].Path), Is.EqualTo("edited 31"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    [Platform("Win")]
    public void FailuresInSeparateGroupsLeaveAnOrderedReceiptForEveryFile()
    {
        // Arrange
        using var first = File.Open(changes[7].Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var second = File.Open(changes[8].Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var third = File.Open(changes[72].Path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var result = sut.ApplyIndependent(changes);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        var failedWrites = failure?.PartialResult?.Where(outcome => outcome.Error != null);
        var errors = failedWrites?.Select(outcome => Path.GetFileName(outcome.Path));
        Assert.That(failure?.PartialResult, Has.Count.EqualTo(FileCount));
        Assert.That(errors, Is.EqualTo(new[] { "File7.cs", "File8.cs", "File72.cs" }));
        Assert.That(failure?.PartialResult?[^1].Replaced, Is.True);
        Assert.That(File.ReadAllText(changes[7].Path), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(changes[8].Path), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(changes[72].Path), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(changes[^1].Path), Is.EqualTo("edited 79"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    private SourceChange Prepare(int index)
    {
        var path = Path.Combine(root.FullName, $"File{index}.cs");
        File.WriteAllText(path, "original");
        var original = sut.Read(path);

        return new SourceChange { Path = path, Original = original, Text = $"edited {index}" };
    }
}
