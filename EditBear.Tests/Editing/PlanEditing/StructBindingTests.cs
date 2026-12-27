using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.PlanEditing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class StructBindingTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private string Item => Path.Combine(root.FullName, "Item.cs");
    private string Consumer => Path.Combine(root.FullName, "Consumer.cs");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void RemovingACaptureCanMakeTheNextFilesTypeArgumentValid()
    {
        // Arrange
        var item = new SourceChange
        {
            Path = Item,
            Text = "struct Item(string s) { public string Get() { string n = s.ToString(); return n; } }"
        };
        var consumer = new SourceChange
        {
            Path = Consumer,
            Text = "class B { int Value<T>() where T : unmanaged => 1; int Get(string s) { string t = s.ToString(); int n = Value<Item>(); return n; } }"
        };
        var rename = Rename();
        var remove = new EditOperation { Selector = "Get", Option = "--replace", Values = ["s.ToString()", "string.Empty"] };
        var group = new EditingGroup { Paths = [Item, Consumer], Operations = [rename, remove] };
        var request = new PlanEditingRequest { Groups = [group], Sources = [item, consumer] };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes[0].Text, Does.Contain("string count = string.Empty; return count;"));
        Assert.That(success?.Value.Changes[1].Text, Does.Contain("int count = Value<Item>(); return count;"));
    }

    [TestCase("struct Item(string s) { public string Get() { string n = string.Empty; return n; } }", "string.Empty", "s")]
    [TestCase("struct Item { public string Text { get { return string.Empty; } } public int Get() { int n = 1; return n; } }", "string.Empty", "field")]
    public void NewManagedFieldInvalidatesTheConsumerBeforeALaterRepair(string source, string previous, string next)
    {
        // Arrange
        var item = new SourceChange { Path = Item, Text = source };
        var consumer = new SourceChange
        {
            Path = Consumer,
            Text = "class B { int Value<T>() where T : unmanaged => 1; int Get() { int n = Value<Item>(); return n; } }"
        };
        var rename = Rename();
        var introduce = new EditOperation { Option = "--replace", Values = [previous, next] };
        var repair = new EditOperation { Selector = "Get", Option = "--replace", Values = ["Value<Item>()", "Value<int>()"] };
        var request = new PlanEditingRequest
        {
            Sources = [item, consumer],
            Groups =
            [
                new EditingGroup { Paths = [Item], Operations = [rename] },
                new EditingGroup { Paths = [Item], Operations = [introduce] },
                new EditingGroup { Paths = [Consumer], Operations = [rename, repair] }
            ]
        };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("Consumer.cs").And.Contain("Group 3. Change 1").And.Contain("CS8377"));
    }

    private EditOperation Rename()
    {
        return new EditOperation { Option = "--rename", Selector = "Get", Values = ["n", "count"] };
    }
}
