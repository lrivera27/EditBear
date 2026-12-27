using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.CheckProject;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class LibraryInputTests
{
    private const string ProjectFile = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>";
    private const string Contract = "public class Invoice { public int Id { get; set; } public void Post(int count) { } }";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-library-");
    private readonly CheckEditProjectUseCase sut = new();
    private string Project => Path.Combine(root.FullName, "Contracts.csproj");
    private string Invoice => Path.Combine(root.FullName, "Invoice.cs");
    private string Extra => Path.Combine(root.FullName, "Extra.cs");

    [SetUp]
    public void SetUp()
    {
        RestoreLibrary();
    }

    private void RestoreLibrary()
    {
        File.WriteAllText(Project, ProjectFile);
        File.WriteAllText(Invoice, Contract);
        File.Delete(Extra);
    }

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCaseSource(nameof(InvalidInputs))]
    public void RechecksTheLibraryWhenItsCompilerInputsChange(string file, string changed, string expected)
    {
        // Arrange
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var updated = ChangeVerifiedLibrary(loadGraph, file, changed);

        // Act
        var result = sut.Execute(updated);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain(expected));
    }

    [TestCaseSource(nameof(InvalidInputs))]
    [TestCase("Contracts.csproj", "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>", "Could not verify restored inputs")]
    public void AcceptsTheRepairedLibraryAfterAFailedCheck(string file, string changed, string expected)
    {
        // Arrange
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var updated = ChangeVerifiedLibrary(loadGraph, file, changed);
        var invalid = sut.Execute(updated);
        var failure = invalid as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain(expected));
        RestoreLibrary();
        var repaired = Load(loadGraph);

        // Act
        var result = sut.Execute(repaired);

        // Assert
        Assert.That(result, Is.TypeOf<Result<Unit>.Success>());
    }

    private Result<EditProjectGraph> ChangeVerifiedLibrary(
        LoadEditGraphUseCase loadGraph,
        string file,
        string changed)
    {
        var original = Load(loadGraph);
        var valid = sut.Execute(original);
        Assert.That(valid, Is.TypeOf<Result<Unit>.Success>());
        var target = Path.Combine(root.FullName, file);
        File.WriteAllText(target, changed);

        return Load(loadGraph);
    }

    private Result<EditProjectGraph> Load(LoadEditGraphUseCase loadGraph)
    {
        var request = new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [], Changes = [], Strict = true },
            Libraries = new ProjectLibraries { Framework = "net10.0", Siblings = [Project] }
        };

        return loadGraph.Execute(request);
    }

    public static IEnumerable<TestCaseData> InvalidInputs()
    {
        yield return new TestCaseData("Invoice.cs", "public class Invoice { public Bad Id { get; set; } }", "compiler error");

        yield return new TestCaseData("Extra.cs", "class Invalid : MissingType { }", "compiler error");
    }
}
