using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.PlanEditing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class GroupPlanningTests
{
    private const int FileCount = 80;
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private readonly PlanEditingUseCase sut = new(new SourceWriter());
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
    public void UnreadableSourcesAreReportedInRequestOrder()
    {
        // Arrange
        File.WriteAllBytes(paths[9], [0xff]);
        File.WriteAllBytes(paths[69], [0xff]);
        var reversed = paths
            .AsEnumerable()
            .Reverse()
            .ToList();
        var change = ReplaceInitialValue();
        var group = new EditingGroup { Paths = reversed, Operations = [change] };
        var request = new PlanEditingRequest { Groups = [group] };

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("Unsupported encoding").And.Contain("Item69.cs"));
    }

    [Test]
    public void EarlierEditFailurePrecedesAnUnreadableSource()
    {
        // Arrange
        File.WriteAllText(paths[4], "class Item4 {}");
        File.WriteAllBytes(paths[5], [0xff]);
        var change = ReplaceInitialValue();
        var group = new EditingGroup { Paths = paths, Operations = [change] };
        var request = new PlanEditingRequest { Groups = [group] };

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("Item4.cs").And.Contain("no exact match"));
    }

    [Test]
    public void LaterGroupsBindAgainstTheEarlierTextInFirstUseOrder()
    {
        // Arrange
        var reversed = paths
            .AsEnumerable()
            .Reverse()
            .ToList();
        var change = ReplaceInitialValue();
        var first = new EditingGroup { Paths = paths, Operations = [change] };
        var rename = Rename("size", "count");
        var second = new EditingGroup { Paths = reversed, Operations = [rename] };
        var request = new PlanEditingRequest { Groups = [first, second] };

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes, Has.Count.EqualTo(FileCount));
        Assert.That(success?.Value.Changes[0].Text, Is.EqualTo("class Item0 { int Read() { var count = 7; return count; } }"));
        Assert.That(success?.Value.Changes[79].Text, Is.EqualTo("class Item79 { int Read() { var count = 7; return count; } }"));
        Assert.That(success?.Value.Changes[79].Original, Is.EqualTo("class Item79 { int Read() { var size = 3; return size; } }"));
    }

    [Test]
    public void ASelectedMethodReportsItsOwnCompilerError()
    {
        // Arrange
        File.WriteAllText(paths[70], "class Item70 { int Read() { var size = Unknown; return size; } }");
        var rename = Rename("size", "count");
        var group = new EditingGroup { Paths = paths, Operations = [rename] };
        var request = new PlanEditingRequest { Groups = [group] };

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("Item70.cs").And.Contain("CS0103").And.Contain("Unknown"));
    }

    [Test]
    public void AnErrorOutsideTheSelectedMethodDoesNotChangeRenamePlanning()
    {
        // Arrange
        File.WriteAllText(paths[70], "class Item70 { int Read() { var size = 3; return size; } int Other() => Unknown; }");
        var rename = Rename("size", "count");
        var group = new EditingGroup { Paths = paths, Operations = [rename] };
        var request = new PlanEditingRequest { Groups = [group] };

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes[70].Text, Is.EqualTo("class Item70 { int Read() { var count = 3; return count; } int Other() => Unknown; }"));
    }

    [Test]
    public void ASecondRenameChecksTheUpdatedMethodForErrors()
    {
        // Arrange
        File.WriteAllText(paths[70], "class Item70 { int Read() { var size = 99; return size; } }");
        var first = Rename("size", "count");
        var change = new EditOperation
        {
            Option = "--replace-total",
            Selector = "Read",
            Counts = [1],
            Values = ["var count = 99;", "var count = Unknown;"]
        };
        var second = Rename("count", "amount");
        var group = new EditingGroup { Paths = paths, Operations = [first, change, second] };
        var request = new PlanEditingRequest { Groups = [group] };

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("Item70.cs").And.Contain("Change 3").And.Contain("CS0103"));
    }

    private string Prepare(int index)
    {
        var path = Path.Combine(root.FullName, $"Item{index}.cs");
        File.WriteAllText(path, $"class Item{index} {{ int Read() {{ var size = 3; return size; }} }}");

        return path;
    }

    private EditOperation ReplaceInitialValue()
    {
        return new EditOperation { Option = "--replace", Values = ["3;", "7;"] };
    }

    private EditOperation Rename(string original, string replacement)
    {
        return new EditOperation { Option = "--rename", Selector = "Read", Values = [original, replacement] };
    }
}
