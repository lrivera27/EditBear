using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SourceSnapshotTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly SourceWriter sut = new();

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [Test]
    public void RejectsAnOriginalThatDoesNotMatchTheReadText()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllText(path, "current");
        sut.Read(path);
        var change = new SourceChange { Path = path, Original = "earlier", Text = "proposed" };

        // Act
        var result = sut.Apply([change]);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Does.StartWith("Source changed since planning"));
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllText(path), Is.EqualTo("current"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void ReadingAgainReturnsTheLatestText()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllText(path, "before");
        sut.Read(path);
        File.WriteAllText(path, "after");

        // Act
        var text = sut.Read(path);

        // Assert
        Assert.That(text, Is.EqualTo("after"));
    }

    [Test]
    public void ReadingAgainDoesNotResetTheOriginalBytes()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllText(path, "before");
        sut.Read(path);
        File.WriteAllText(path, "before", Encoding.Unicode);
        var original = sut.Read(path);
        var change = new SourceChange { Path = path, Original = original, Text = "after" };

        // Act
        var result = sut.ApplyIndependent([change]);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Does.StartWith("Source changed since planning"));
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllText(path), Is.EqualTo("before"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void InvalidBytesSavedAfterPlanningAreReportedAsAConflict()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllText(path, "A");
        var original = sut.Read(path);
        var change = new SourceChange { Path = path, Original = original, Text = "after" };
        File.WriteAllBytes(path, [0xff]);

        // Act
        var result = sut.Apply([change]);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Does.StartWith("Source changed since planning"));
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(new byte[] { 0xff }));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [TestCase(0)]
    [TestCase(2048)]
    [TestCase(65536)]
    [TestCase(131072)]
    public void ChangedLastByteStopsTheWholeBatch(int prefixLength)
    {
        // Arrange
        var first = Path.Combine(folder.FullName, "First.cs");
        var last = Path.Combine(folder.FullName, "Last.cs");
        var prefix = new string('x', prefixLength);
        File.WriteAllText(first, "unchanged");
        File.WriteAllText(last, prefix + "A");
        var update = new SourceChange { Path = first, Original = sut.Read(first), Text = "proposed" };
        var stale = new SourceChange { Path = last, Original = sut.Read(last), Text = "edited" };
        File.WriteAllText(last, prefix + "B");

        // Act
        var result = sut.ApplyIndependent([update, stale]);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.Error, Does.StartWith("Source changed since planning").And.Contain("Last.cs"));
        Assert.That(failure?.HasPartialResult, Is.False);
        Assert.That(File.ReadAllText(first), Is.EqualTo("unchanged"));
        Assert.That(File.ReadAllText(last), Does.EndWith("B"));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void ReplacementWithoutAnEarlierReadKeepsTheOriginalEncoding()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllBytes(path, [0, 0, 0xfe, 0xff, 0, 0, 0, 65]);
        var change = new SourceChange { Path = path, Original = "A", Text = "é" };

        // Act
        var result = sut.Apply([change]);

        // Assert
        var success = result as Result<List<WriteOutcome>>.Success;
        Assert.That(success?.Value[0].Replaced, Is.True);
        Assert.That(success?.Value[0].Error, Is.Null);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(new byte[] { 0, 0, 0xfe, 0xff, 0, 0, 0, 0xe9 }));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [TestCase(0)]
    [TestCase(2048)]
    [TestCase(65536)]
    [TestCase(131073)]
    public void ReplacingAnEmptyFileChecksTheEntireResult(int length)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllText(path, string.Empty);
        var text = new string('y', length);
        var change = new SourceChange { Path = path, Original = sut.Read(path), Text = text };

        // Act
        var result = sut.Apply([change]);

        // Assert
        var success = result as Result<List<WriteOutcome>>.Success;
        Assert.That(success?.Value[0].Replaced, Is.True);
        Assert.That(success?.Value[0].Error, Is.Null);
        Assert.That(File.ReadAllText(path), Is.EqualTo(text));
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    [Platform("Win")]
    [SupportedOSPlatform("windows")]
    public void UnreadableDestinationLeavesTheDependentSourceIntact()
    {
        // Arrange
        var restricted = folder.CreateSubdirectory("Restricted");
        DenyReadingNewFiles(restricted);
        var target = Path.Combine(restricted.FullName, "Moved.cs");
        var source = Path.Combine(folder.FullName, "Source.cs");
        File.WriteAllText(source, "class Moved {}");
        var create = new SourceChange { Path = target, Text = "class Moved {}" };
        var remove = new SourceChange { Path = source, Original = sut.Read(source), Text = string.Empty };

        // Act
        var result = sut.Apply([create, remove]);

        // Assert
        var failure = result as Result<List<WriteOutcome>>.Failure;
        Assert.That(failure?.PartialResult, Has.Count.EqualTo(1));
        Assert.That(failure?.PartialResult?[0].Path, Is.EqualTo(target));
        Assert.That(failure?.PartialResult?[0].Replaced, Is.True);
        Assert.That(failure?.PartialResult?[0].Error, Is.Not.Empty);
        Assert.That(File.Exists(target), Is.True);
        Assert.That(File.ReadAllText(source), Is.EqualTo("class Moved {}"));
        Assert.That(restricted.GetFiles("*.tmp"), Is.Empty);
        Assert.That(folder.GetFiles("*.tmp"), Is.Empty);
    }

    [SupportedOSPlatform("windows")]
    private void DenyReadingNewFiles(DirectoryInfo directory)
    {
        // Allow staging and renaming, then deny the read through the final path
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("Missing Windows user.");
        var deny = new FileSystemAccessRule(
            owner,
            FileSystemRights.ReadData,
            InheritanceFlags.ObjectInherit,
            PropagationFlags.InheritOnly,
            AccessControlType.Deny);
        var access = directory.GetAccessControl();
        access.AddAccessRule(deny);
        directory.SetAccessControl(access);
    }
}
