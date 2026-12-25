using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.DiscoverFiles;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DiscoverFilesUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-discover-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCase(SourceScope.Workspace, "App.csproj", "Store.cs")]
    [TestCase(SourceScope.Checkout, "Store.cs")]
    public void RespectsCheckoutBoundariesInFileOrder(SourceScope scope, params string[] expected)
    {
        // Arrange
        var testFileNames = new TestFileNames();
        var sut = new DiscoverFilesUseCase(testFileNames);
        var app = root.CreateSubdirectory("App");
        var nested = app.CreateSubdirectory("Nested");
        var build = root.CreateSubdirectory("obj");
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), string.Empty);
        File.WriteAllText(Path.Combine(app.FullName, ".git"), "gitdir: elsewhere");
        File.WriteAllText(Path.Combine(app.FullName, "App.csproj"), "<Project/>");
        nested.CreateSubdirectory(".git");
        File.WriteAllText(Path.Combine(nested.FullName, "Other.cs"), string.Empty);
        File.WriteAllText(Path.Combine(build.FullName, "Generated.cs"), string.Empty);

        // Act
        var names = sut.Execute(root, scope).Select(file => file.Name).ToList();

        // Assert
        Assert.That(names, Is.EqualTo(expected));
    }

    [Test]
    public void ReadsTheDirectoryOnlyWhenEnumerated()
    {
        // Arrange
        var testFileNames = new TestFileNames();
        var sut = new DiscoverFilesUseCase(testFileNames);
        var files = sut.Execute(root, SourceScope.Checkout);
        File.WriteAllText(Path.Combine(root.FullName, "Added.cs"), string.Empty);

        // Act
        var names = files.Select(file => file.Name).ToList();

        // Assert
        Assert.That(names, Is.EqualTo(new List<string> { "Added.cs" }));
    }
}
