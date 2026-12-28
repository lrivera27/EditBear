using System.Text;
using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.ReadProject;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ReadEditProjectUseCaseTests
{
    private const int FileCount = 80;
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private readonly ReadEditProjectUseCase sut = new();
    private List<string> paths = [];

    [SetUp]
    public void SetUp()
    {
        paths = Enumerable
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
    public void PlannedTextWinsWithoutReadingTheReplacedSource()
    {
        // Arrange
        File.WriteAllBytes(paths[4], [0xff]);
        var planned = new SourceChange { Path = paths[4], Text = "planned" };
        var request = Project([planned]);

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<ReadEditProjectResult>.Success;
        Assert.That(success?.Value.Sources, Has.Count.EqualTo(FileCount));
        Assert.That(success?.Value.Sources[4], Is.SameAs(planned));
        Assert.That(success?.Value.Sources[5].Text, Is.EqualTo("input 5"));
        Assert.That(request.Changes, Has.Count.EqualTo(1));
    }

    [Test]
    public void EarliestUnreadableSourceWinsAcrossFolders()
    {
        // Arrange
        var later = root.CreateSubdirectory("More");
        var other = Path.Combine(later.FullName, "First.cs");
        File.WriteAllBytes(paths[70], [0xff]);
        File.WriteAllBytes(paths[71], [0xfd]);
        File.WriteAllBytes(other, [0xc3]);
        var request = Project([]);

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<ReadEditProjectResult>.Failure;
        Assert.That(failure?.Error, Does.Contain(paths[70]));
    }

    [Test]
    public void ASecondReadUsesTheLatestSourceBytes()
    {
        // Arrange
        var request = Project([]);
        var first = sut.Execute(request) as Result<ReadEditProjectResult>.Success;
        Assert.That(first?.Value.Sources[79].Original, Is.EqualTo("input 79"));
        File.WriteAllText(paths[79], "revised", Encoding.BigEndianUnicode);

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<ReadEditProjectResult>.Success;
        Assert.That(success?.Value.Sources[79].Original, Is.EqualTo("revised"));
        Assert.That(success?.Value.Sources[79].Text, Is.EqualTo("revised"));
    }

    [Test]
    public void ExplicitTargetsOutsideTheWalkStillFollowDiscoveredFiles()
    {
        // Arrange
        var ignored = root.CreateSubdirectory("obj");
        var outside = Path.Combine(ignored.FullName, "Generated.cs");
        var other = Path.Combine(ignored.FullName, "Unrelated.cs");
        File.WriteAllBytes(other, [0xff]);
        var planned = new SourceChange { Path = outside, Text = "generated" };
        var request = Project([planned]);
        request.Targets.Add(planned);

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<ReadEditProjectResult>.Success;
        Assert.That(success?.Value.Sources, Has.Count.EqualTo(81));
        Assert.That(success?.Value.Sources[79].Path, Does.EndWith("File79.cs"));
        Assert.That(success?.Value.Sources[80], Is.SameAs(planned));
    }

    private string Prepare(int index)
    {
        var path = Path.Combine(root.FullName, $"File{index:D2}.cs");
        File.WriteAllText(path, $"input {index}");

        return path;
    }

    private EditProject Project(List<SourceChange> changes)
    {
        return new EditProject
        {
            Directory = root,
            Changes = changes,
            References = new ReadRestoredReferencesRequest()
        };
    }
}
