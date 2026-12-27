using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.LoadGraph;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class LoadEditGraphUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-graph-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void RejectsAProjectThatStopsBeingALibrary()
    {
        // Arrange
        var project = Path.Combine(root.FullName, "Contracts.csproj");
        File.WriteAllText(project, "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
        var request = new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [], Changes = [], Strict = true },
            Libraries = new ProjectLibraries { Framework = "net10.0", Siblings = [project] }
        };
        var metadata = new EditCompilation();
        var sut = new LoadEditGraphUseCase(metadata);
        var before = sut.Execute(request);
        Assert.That(before, Is.TypeOf<Result<EditProjectGraph>.Success>());
        File.WriteAllText(project, "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>");

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditProjectGraph>.Failure;
        Assert.That(failure?.Error, Does.Contain("Could not verify restored inputs"));
    }

    [TestCase("Z.dll", "A.dll")]
    [TestCase("A.dll", "Z.dll")]
    public void ReportsOnlyTheFirstUnavailableReference(string first, string second)
    {
        // Arrange
        var left = Path.Combine(root.FullName, first);
        var right = Path.Combine(root.FullName, second);
        var request = new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [], Changes = [] },
            Libraries = new ProjectLibraries { Libraries = [left, right] }
        };
        var metadata = new EditCompilation();
        var sut = new LoadEditGraphUseCase(metadata);

        // Act
        var result = sut.Execute(request);

        // Assert
        var failure = result as Result<EditProjectGraph>.Failure;
        Assert.That(failure?.Error, Does.Contain(first).And.Not.Contain(second));
    }
}
