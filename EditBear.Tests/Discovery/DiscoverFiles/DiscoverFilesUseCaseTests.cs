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
        var sut = CreateUseCase();
        var request = new DiscoverFilesRequest { ScanPath = root.FullName, ScanScope = scope };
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
        var result = sut.Execute(request);

        // Assert
        var names = SelectedFiles(result).Select(file => file.Name);
        Assert.That(names, Is.EqualTo(expected));
    }

    [Test]
    public void PreservesTheOriginalRequestEvenWhenTheDirectoryIsEmpty()
    {
        // Arrange
        var testFiles = new TestFileNames();
        var sut = new DiscoverFilesUseCase<DefinitionsRequest>(testFiles);
        var request = new DefinitionsRequest { Path = root.FullName, Names = ["Store"] };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Request")
            .SameAs(request));
        Assert.That(result, Has
            .Property("Value")
            .Property("Files").Empty);
    }

    [Test]
    public void ReadsTheDirectoryOnlyWhenEnumerated()
    {
        // Arrange
        var sut = CreateUseCase();
        var request = new DiscoverFilesRequest { ScanPath = root.FullName, ScanScope = SourceScope.Checkout };
        var result = sut.Execute(request);
        File.WriteAllText(Path.Combine(root.FullName, "Added.cs"), string.Empty);

        // Act
        var names = SelectedFiles(result).Select(file => file.Name);

        // Assert
        Assert.That(names, Is.EqualTo(new List<string> { "Added.cs" }));
    }

    [TestCase("StoreTests.cs")]
    [TestCase("StoreTests.vb")]
    public void SelectsAnExplicitTestFileWithoutScanningItsSiblings(string name)
    {
        // Arrange
        var sut = CreateUseCase();
        var path = Path.Combine(root.FullName, name);
        File.WriteAllText(path, string.Empty);
        File.WriteAllText(Path.Combine(root.FullName, "Sibling.cs"), string.Empty);
        var request = new DiscoverFilesRequest { ScanPath = path, ScanScope = SourceScope.Workspace, ExcludeTests = true };

        // Act
        var result = sut.Execute(request);

        // Assert
        var paths = SelectedFiles(result).Select(file => file.FullName);
        Assert.That(paths, Is.EqualTo(new List<string> { path }));
    }

    [Test]
    public void RejectsAnExistingNonSourceFile()
    {
        // Arrange
        var sut = CreateUseCase();
        var path = Path.Combine(root.FullName, "Readme.txt");
        File.WriteAllText(path, "Store");
        var request = new DiscoverFilesRequest { ScanPath = path, ScanScope = SourceScope.Workspace };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DiscoverFilesResult<DiscoverFilesRequest>>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains(path));
    }

    [Test]
    public void RejectsMissingPathsBeforeEnumeration()
    {
        // Arrange
        var sut = CreateUseCase();
        var path = Path.Combine(root.FullName, "Missing.cs");
        var request = new DiscoverFilesRequest { ScanPath = path, ScanScope = SourceScope.Workspace };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DiscoverFilesResult<DiscoverFilesRequest>>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains(path));
    }

    private DiscoverFilesUseCase<DiscoverFilesRequest> CreateUseCase()
    {
        var testFileNames = new TestFileNames();

        return new DiscoverFilesUseCase<DiscoverFilesRequest>(testFileNames);
    }

    private IEnumerable<FileInfo> SelectedFiles(Result<DiscoverFilesResult<DiscoverFilesRequest>> result)
    {
        if (result is Result<DiscoverFilesResult<DiscoverFilesRequest>>.Success success)
        {
            return success.Value.Files;
        }

        throw new AssertionException("Expected file discovery to succeed.");
    }
}
