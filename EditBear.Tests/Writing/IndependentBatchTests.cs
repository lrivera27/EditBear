using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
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
    public void ShortEditsAfterLargeEditsWriteOnlyThePlannedBytes()
    {
        // Arrange
        var large = new string('x', 70000);
        var texts = Enumerable
            .Repeat(large, 40)
            .Concat(Enumerable.Repeat(string.Empty, 38))
            .Append("é")
            .Append("done")
            .ToList();
        var mixed = changes
            .Select((change, index) => new SourceChange
            {
                Path = change.Path,
                Original = change.Original,
                Text = texts[index]
            })
            .ToList();

        // Act
        var result = sut.ApplyIndependent(mixed);

        // Assert
        var success = result as Result<List<WriteOutcome>>.Success;
        Assert.That(success?.Value, Has.Count.EqualTo(FileCount));
        Assert.That(success?.Value, Has.All.Property("Replaced").True);
        Assert.That(success?.Value, Has.All.Property("Error").Null);
        Assert.That(File.ReadAllText(mixed[0].Path), Is.EqualTo(large));
        Assert.That(File.ReadAllText(mixed[39].Path), Is.EqualTo(large));
        Assert.That(File.ReadAllBytes(mixed[40].Path), Is.Empty);
        Assert.That(File.ReadAllBytes(mixed[77].Path), Is.Empty);
        Assert.That(File.ReadAllBytes(mixed[78].Path), Is.EqualTo(new byte[] { 0xc3, 0xa9 }));
        Assert.That(File.ReadAllText(mixed[79].Path), Is.EqualTo("done"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [TestCase(7)]
    [TestCase(8)]
    [TestCase(FileCount)]
    public void InvalidTextInTheLastChangeStopsTheBatchBeforeStaging(int count)
    {
        // Arrange
        var batch = changes
            .Take(count)
            .ToList();
        batch[^1].Text = "\ud800";

        // Act
        var result = sut.ApplyIndependent(batch);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Is.Not.Empty);
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllText(batch[0].Path), Is.EqualTo("original"));
        Assert.That(File.ReadAllText(batch[^1].Path), Is.EqualTo("original"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [TestCase(7)]
    [TestCase(8)]
    [TestCase(9)]
    [TestCase(24)]
    [TestCase(25)]
    [TestCase(63)]
    [TestCase(64)]
    [TestCase(81)]
    public void LastReplacementKeepsItsOwnEncodingAndByteCount(int count)
    {
        // Arrange
        var path = Path.Combine(root.FullName, "Last.cs");
        File.WriteAllText(path, "first", Encoding.BigEndianUnicode);
        var original = sut.Read(path);
        var batch = changes
            .Take(count - 1)
            .ToList();
        batch.Add(new SourceChange { Path = path, Original = original, Text = "OK" });

        // Act
        var result = sut.ApplyIndependent(batch);

        // Assert
        var success = result as Result<List<WriteOutcome>>.Success;
        Assert.That(success?.Value, Has.Count.EqualTo(count));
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

    [TestCase(7, 5, "edited 5")]
    [TestCase(8, 6, "edited 6")]
    [TestCase(9, 7, "edited 7")]
    [TestCase(63, 61, "edited 61")]
    [TestCase(FileCount, 78, "edited 78")]
    [Platform("Win")]
    public void FirstAndLastSharingFailuresKeepEverySuccessfulWriteBetweenThem(
        int count,
        int expectedWrites,
        string lastSuccessfulText)
    {
        // Arrange
        var batch = changes
            .Take(count)
            .ToList();
        using var first = File.Open(batch[0].Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var last = File.Open(batch[^1].Path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var result = sut.ApplyIndependent(batch);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        var replaced = failure?.PartialResult?.Count(outcome => outcome.Replaced && outcome.Error == null);
        Assert.That(failure?.PartialResult, Has.Count.EqualTo(count));
        Assert.That(failure?.PartialResult?[0].Error, Is.Not.Empty);
        Assert.That(failure?.Error, Is.EqualTo(failure?.PartialResult?[0].Error));
        Assert.That(failure?.PartialResult?[^1].Error, Is.Not.Empty);
        Assert.That(replaced, Is.EqualTo(expectedWrites));
        Assert.That(File.ReadAllText(batch[1].Path), Is.EqualTo("edited 1"));
        Assert.That(File.ReadAllText(batch[^2].Path), Is.EqualTo(lastSuccessfulText));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    [Platform("Win")]
    [SupportedOSPlatform("windows")]
    public void StagingFailurePreservesTheOriginalAndReportsBothNeighbors()
    {
        // Arrange
        var folder = root.CreateSubdirectory("Restricted");
        var path = Path.Combine(folder.FullName, "Existing.cs");
        File.WriteAllText(path, "original");
        var original = sut.Read(path);
        var restricted = new SourceChange { Path = path, Original = original, Text = "edited" };
        changes.Insert(30, restricted);
        DenyFileCreation(folder);

        // Act
        var result = sut.ApplyIndependent(changes);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.PartialResult, Has.Count.EqualTo(81));
        Assert.That(failure?.PartialResult?[29].Replaced, Is.True);
        Assert.That(failure?.PartialResult?[30].Replaced, Is.False);
        Assert.That(failure?.PartialResult?[30].Error, Is.Not.Empty);
        Assert.That(failure?.PartialResult?[31].Replaced, Is.True);
        Assert.That(File.ReadAllText(path), Is.EqualTo("original"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [SupportedOSPlatform("windows")]
    private void DenyFileCreation(DirectoryInfo folder)
    {
        // The temporary folder still permits deletion during fixture cleanup
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("Missing Windows user.");
        var deny = new FileSystemAccessRule(owner, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var access = folder.GetAccessControl();
        access.AddAccessRule(deny);
        folder.SetAccessControl(access);
    }

    private SourceChange Prepare(int index)
    {
        var path = Path.Combine(root.FullName, $"File{index}.cs");
        File.WriteAllText(path, "original");
        var original = sut.Read(path);

        return new SourceChange { Path = path, Original = original, Text = $"edited {index}" };
    }
}
