using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.ResolveEditProjects;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ResolveEditProjectsUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-scopes-");

    [SetUp]
    public void SetUp()
    {
        var project = Path.Combine(root.FullName, "App.csproj");
        File.WriteAllText(project, "<Project />");
        root.CreateSubdirectory("Models");
    }

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void RechecksTheNearestProjectOnTheNextRequest()
    {
        // Arrange
        var first = Path.Combine(root.FullName, "Models", "Item.cs");
        var second = Path.Combine(root.FullName, "Models", "Price.cs");
        var request = CheckBoth(first, second);
        var sut = new ResolveEditProjectsUseCase([]);
        var initial = sut.Execute(request) as Result<List<EditProject>>.Success;
        Assert.That(initial?.Value.Single().References.Project, Does.EndWith("App.csproj"));
        var nested = Path.Combine(root.FullName, "Models", "Models.csproj");
        File.WriteAllText(nested, "<Project />");

        // Act
        var result = sut.Execute(request);

        // Assert
        var resolved = result as Result<List<EditProject>>.Success;
        var project = resolved?.Value.Single();
        Assert.That(project?.References.Project, Is.EqualTo(nested));
        Assert.That(project?.Targets, Is.EqualTo(request.Changes));
    }

    [Test]
    public void KeepsANestedWorktreeSeparateFromTheSurroundingProject()
    {
        // Arrange
        var marker = Path.Combine(root.FullName, "Models", ".git");
        File.WriteAllText(marker, "gitdir: ../repo.git/worktrees/models");
        var first = Path.Combine(root.FullName, "Models", "Item.cs");
        var second = Path.Combine(root.FullName, "Price.cs");
        var request = CheckBoth(first, second);
        var sut = new ResolveEditProjectsUseCase([]);

        // Act
        var result = sut.Execute(request);

        // Assert
        var resolved = result as Result<List<EditProject>>.Success;
        Assert.That(resolved?.Value, Has.Count.EqualTo(2));
        Assert.That(resolved?.Value[0].References.Project, Is.Null);
        Assert.That(resolved?.Value[1].References.Project, Does.EndWith("App.csproj"));
    }

    private ResolveEditProjectsRequest CheckBoth(string first, string second)
    {
        return new ResolveEditProjectsRequest
        {
            Changes =
            [
                new SourceChange { Path = first, Text = "class Item {}" },
                new SourceChange { Path = second, Text = "class Price {}" }
            ],
            CheckedPaths = [first, second]
        };
    }
}
