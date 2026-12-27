using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.PlanEditing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class RenameProjectTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private string First => Path.Combine(root.FullName, "First.cs");
    private string Second => Path.Combine(root.FullName, "Nested", "Second.cs");
    private string Rules => Path.Combine(root.FullName, "Rules.cs");

    [SetUp]
    public void SetUp()
    {
        root.CreateSubdirectory("Nested");
        var project = Path.Combine(root.FullName, "Shop.csproj");
        File.WriteAllText(project, "<Project />");
    }

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void LaterGroupBindsToAnUpdatedDeclarationAcrossFolders()
    {
        // Arrange
        File.WriteAllText(First, "class A { int Get() { int n = 1; return n; } }");
        File.WriteAllText(Second, "class B { int Get() { int count = Rules.Current(); return count; } }");
        File.WriteAllText(Rules, "class Rules { public static int Old() => 2; }");
        var first = Rename("n", "count");
        var expose = new EditOperation { Option = "--replace", Values = ["Old()", "Current()"] };
        var last = Rename("count", "size");
        var request = new PlanEditingRequest
        {
            Groups =
            [
                new EditingGroup { Paths = [First], Operations = [first] },
                new EditingGroup { Paths = [Rules], Operations = [expose] },
                new EditingGroup { Paths = [Second, First], Operations = [last] }
            ]
        };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes[2].Text, Is.EqualTo("class B { int Get() { int size = Rules.Current(); return size; } }"));
    }

    [Test]
    public void RemovingADeclarationInvalidatesTheNextConsumersBinding()
    {
        // Arrange
        File.WriteAllText(First, "class A { int Get() { int n = 1; return n; } }");
        File.WriteAllText(Second, "class B { int Get() { int count = Rules.Current(); return count; } }");
        File.WriteAllText(Rules, "class Rules { public static int Current() => 2; }");
        var first = Rename("n", "count");
        var hide = new EditOperation { Option = "--replace", Values = ["Current()", "Old()"] };
        var last = Rename("count", "size");
        var request = new PlanEditingRequest
        {
            Groups =
            [
                new EditingGroup { Paths = [First], Operations = [first] },
                new EditingGroup { Paths = [Rules], Operations = [hide] },
                new EditingGroup { Paths = [First, Second], Operations = [last] }
            ]
        };
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("Second.cs").And.Contain("Group 3. Change 1").And.Contain("CS0117"));
    }

    [Test]
    public void NestedProjectsKeepConflictingTypesSeparate()
    {
        // Arrange
        var nestedProject = Path.Combine(root.FullName, "Nested", "Nested.csproj");
        File.WriteAllText(nestedProject, "<Project />");
        File.WriteAllText(First, "class Amount { int Get() { int n = Price; return n; } int Price = 1; }");
        File.WriteAllText(Second, "class Amount { int Get() { int n = Tax; return n; } int Tax = 2; }");
        var request = RenameBoth();
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes[0].Text, Is.EqualTo("class Amount { int Get() { int size = Price; return size; } int Price = 1; }"));
        Assert.That(success?.Value.Changes[1].Text, Is.EqualTo("class Amount { int Get() { int size = Tax; return size; } int Tax = 2; }"));
    }

    [Test]
    public void ConditionalSiblingStillBlocksTheWholeRename()
    {
        // Arrange
        File.WriteAllText(First, "class A { int Get() { int n = 1; return n; } }");
        File.WriteAllText(Second, "class B { int Get() { int n = 2; return n; } }");
        File.WriteAllText(Rules, "#if CUSTOM\nclass Rules {}\n#endif");
        var request = RenameBoth();
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditingPlan>.Failure;
        Assert.That(failure?.Error, Does.Contain("First.cs").And.Contain("Cannot bind local with conditional compilation."));
    }

    [TestCase("true")]
    [TestCase("enable")]
    public void UsesTheSameImplicitImportsAsProjectValidation(string setting)
    {
        // Arrange
        var project = Path.Combine(root.FullName, "Shop.csproj");
        File.WriteAllText(project, $"<Project><PropertyGroup><ImplicitUsings>{setting}</ImplicitUsings></PropertyGroup></Project>");
        File.WriteAllText(First, "class A { int Get() { List<int> n = []; return n.Count; } }");
        File.WriteAllText(Second, "class B { string Get() { HttpMethod n = HttpMethod.Get; return n.Method; } }");
        var request = RenameBoth();
        var sut = new PlanEditingUseCase(new SourceWriter());

        // Act
        var result = sut.Execute(request);

        // Assert
        var success = result as Result<EditingPlan>.Success;
        Assert.That(success?.Value.Changes[0].Text, Is.EqualTo("class A { int Get() { List<int> size = []; return size.Count; } }"));
        Assert.That(success?.Value.Changes[1].Text, Is.EqualTo("class B { string Get() { HttpMethod size = HttpMethod.Get; return size.Method; } }"));
    }

    private PlanEditingRequest RenameBoth()
    {
        var rename = Rename("n", "size");
        var group = new EditingGroup { Paths = [First, Second], Operations = [rename] };

        return new PlanEditingRequest { Groups = [group] };
    }

    private EditOperation Rename(string oldName, string newName)
    {
        return new EditOperation { Option = "--rename", Selector = "Get", Values = [oldName, newName] };
    }
}
