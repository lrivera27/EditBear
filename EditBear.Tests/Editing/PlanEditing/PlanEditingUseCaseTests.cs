using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class PlanEditingUseCaseTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [Test]
    public void MissingFileReturnsAPlanningFailure()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Missing.cs");
        var request = new PlanEditingRequest { Groups = [new EditingGroup { Paths = [path] }] };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<EditingPlan>.Failure>());
        Assert.That(File.Exists(path), Is.False);
    }

    [Test]
    public void LocalRenameBindsAgainstNewSourcesFromEarlierRefactorSteps()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.cs");
        var source = "class Item : IItem { void Run() { IItem self = this; } }";
        var item = new SourceChange { Path = path, Text = source };
        var contract = new SourceChange { Path = Path.Combine(folder.FullName, "IItem.cs"), Text = "interface IItem {}" };
        var rename = new EditOperation { Option = "--rename", Selector = "Run", Values = ["self", "current"] };
        var request = new PlanEditingRequest
        {
            Sources = [item, contract],
            Groups = [new EditingGroup { Paths = [path], Operations = [rename] }]
        };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<EditingPlan>.Success>());
        Assert.That(result is Result<EditingPlan>.Success
        {
            Value.Changes: [{ Text: "class Item : IItem { void Run() { IItem current = this; } }" }, _]
        }, Is.True);
        Assert.That(item.Text, Is.EqualTo(source));
        Assert.That(File.Exists(contract.Path), Is.False);
    }

    [TestCase("2", true)]
    [TestCase("7", false)]
    public void InMemoryPlanningPreservesThePreviousSources(string secondAnchor, bool success)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.cs");
        var previous = new SourceChange { Path = path, Original = "class Item { int N = 0; }", Text = "class Item { int N = 1; }" };
        var first = new EditOperation { Option = "--replace", Values = ["1", "2"] };
        var second = new EditOperation { Option = "--replace", Values = [secondAnchor, "3"] };
        var request = new PlanEditingRequest
        {
            Sources = [previous],
            Groups =
            [
                new EditingGroup { Paths = [path], Operations = [first] },
                new EditingGroup { Paths = [path], Operations = [second] }
            ]
        };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result is Result<EditingPlan>.Success, Is.EqualTo(success));
        Assert.That(previous.Text, Is.EqualTo("class Item { int N = 1; }"));
        Assert.That(previous.Original, Is.EqualTo("class Item { int N = 0; }"));
        Assert.That(File.Exists(path), Is.False);
    }
}
