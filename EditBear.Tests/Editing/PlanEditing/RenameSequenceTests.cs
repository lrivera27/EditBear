using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.PlanEditing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class RenameSequenceTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private string First => Path.Combine(root.FullName, "First.cs");
    private string Second => Path.Combine(root.FullName, "Second.cs");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void RebindsInsertedLocalsAndPreservesTheOriginalSnapshot()
    {
        // Arrange
        var first = new SourceChange { Path = First, Text = "class A { int Get() { int n = 1; return n; } }" };
        var second = new SourceChange { Path = Second, Text = "class B { int Get() { int n = 2; return n; } }" };
        var introduce = new EditOperation
        {
            Option = "--replace",
            Selector = "Get",
            Values = ["return price;", "int total = price + 3; return total;"]
        };
        var group = new EditingGroup
        {
            Paths = [Second, First],
            Operations = [Rename("n", "price"), introduce, Rename("total", "cost")]
        };
        var request = new PlanEditingRequest { Sources = [first, second], Groups = [group] };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes[0].Text, Is.EqualTo("class A { int Get() { int price = 1; int cost = price + 3; return cost; } }"));
        Assert.That(success?.Value.Changes[1].Text, Is.EqualTo("class B { int Get() { int price = 2; int cost = price + 3; return cost; } }"));
        Assert.That(first.Text, Is.EqualTo("class A { int Get() { int n = 1; return n; } }"));
        Assert.That(second.Text, Is.EqualTo("class B { int Get() { int n = 2; return n; } }"));
    }

    [Test]
    public void RepeatedGroupSeesOnlyItsOwnPreviousNames()
    {
        // Arrange
        var first = new SourceChange { Path = First, Text = "class A { int Get() { int size = 1; return size; } }" };
        var second = new SourceChange { Path = Second, Text = "class B { int Get() { int count = 2; return count; } }" };
        var start = new EditingGroup { Paths = [First], Operations = [Rename("size", "count")] };
        var finish = new EditingGroup { Paths = [Second, First], Operations = [Rename("count", "total")] };
        var request = new PlanEditingRequest { Sources = [first, second], Groups = [start, finish] };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes[0].Text, Is.EqualTo("class A { int Get() { int total = 1; return total; } }"));
        Assert.That(success?.Value.Changes[1].Text, Is.EqualTo("class B { int Get() { int total = 2; return total; } }"));
        Assert.That(success?.Value.Groups[1].Steps[0].Number, Is.EqualTo(1));
        Assert.That(success?.Value.Groups[1].Steps[1].Number, Is.EqualTo(2));
    }

    [Test]
    public void EarlierFileWithNoNetChangePrecedesALaterMissingLocal()
    {
        // Arrange
        var first = new SourceChange { Path = First, Text = "class A { int Get() { int n = 3; return n; } }" };
        var second = new SourceChange { Path = Second, Text = "class B { int Get() => 4; }" };
        var group = new EditingGroup { Paths = [First, Second], Operations = [Rename("n", "value"), Rename("value", "n")] };
        var request = new PlanEditingRequest { Sources = [first, second], Groups = [group] };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("First.cs").And.Contain("No change to this file.").And.Not.Contain("Second.cs"));
    }

    [Test]
    public void EarlierSelectionErrorPrecedesALaterMissingFile()
    {
        // Arrange
        File.WriteAllText(First, "class A {}");
        var group = new EditingGroup { Paths = [First, Second], Operations = [Rename("n", "size")] };
        var request = new PlanEditingRequest { Groups = [group] };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("First.cs").And.Contain("Could not find method").And.Not.Contain("Second.cs"));
    }

    [Test]
    public void FirstSelectorFailurePrecedesAnInvalidReference()
    {
        // Arrange
        var first = new SourceChange { Path = First, Text = "class A {}" };
        var second = new SourceChange { Path = Second, Text = "class B {}" };
        var group = new EditingGroup { Paths = [First, Second], Operations = [Rename("n", "size")] };
        var request = new PlanEditingRequest { Sources = [first, second], Groups = [group] };
        var sut = new PlanEditingUseCase(new SourceWriter(), [""]);

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("First.cs").And.Contain("Could not find method"));
    }

    [Test]
    public void EarlierFileCanFailALaterStepAfterAnotherFileAlreadyFailed()
    {
        // Arrange
        var third = Path.Combine(root.FullName, "Third.cs");
        var fourth = Path.Combine(root.FullName, "Fourth.cs");
        var rename = Rename("n", "value");
        var conflict = Rename("value", "total");
        var group = new EditingGroup { Paths = [First, Second, third, fourth], Operations = [rename, conflict] };
        var request = new PlanEditingRequest
        {
            Sources =
            [
                new SourceChange { Path = First, Text = "class A { int Get() { int n = 1; return n; } }" },
                new SourceChange { Path = Second, Text = "class B { int Get() { int n = 2; int total = 3; return n + total; } }" },
                new SourceChange { Path = third, Text = "class C { int Get() { int n = 4; return n; } }" },
                new SourceChange { Path = fourth, Text = "class D { int Get() => 5; }" }
            ],
            Groups = [group]
        };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("Second.cs").And.Contain("Change 2").And.Contain("total").And.Not.Contain("Fourth.cs"));
    }

    private EditOperation Rename(string oldName, string newName)
    {
        return new EditOperation { Option = "--rename", Selector = "Get", Values = [oldName, newName] };
    }
}
