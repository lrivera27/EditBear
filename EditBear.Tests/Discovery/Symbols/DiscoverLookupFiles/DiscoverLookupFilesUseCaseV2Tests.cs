using EditBear.Discovery;
using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols.DiscoverLookupFiles;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DiscoverLookupFilesUseCaseV2Tests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-discover-lookup-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCase("find", "Load", "Store.csproj")]
    [TestCase("definition", "Load", null)]
    public void RejectsOtherWorkflowsBeforeCheckingThePath(string verb, string selector, string? project)
    {
        // Arrange
        var sut = CreateUseCase();
        var request = new LookupRequest
        {
            Verb = verb,
            Selectors = [selector],
            Project = project,
            Path = Path.Combine(root.FullName, "Missing")
        };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DiscoverLookupFilesResult>.Failure>());
        Assert.That(result, Has.Property("Error").EqualTo("Expected a symbol search without an explicit project."));
    }

    [Test]
    public void QualifiedSearchReadsProjectSettingsAndReturnsOnlySourcePaths()
    {
        // Arrange
        var sut = CreateUseCase();
        var source = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(source, "class Store { }");
        File.WriteAllText(Path.Combine(root.FullName, "Store.csproj"),
            "<Project><PropertyGroup><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
        var request = new LookupRequest { Verb = "callers", Path = root.FullName, Selectors = ["Store.Load"] };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has.Property("Value").Property("ImplicitUsings").True);
        Assert.That(result, Has.Property("Value").Property("Paths").EqualTo(new List<string> { source }));
    }

    [Test]
    public void EmptyDirectoryReturnsAnEmptySourceList()
    {
        // Arrange
        var sut = CreateUseCase();
        var request = new LookupRequest { Verb = "find", Path = root.FullName, Selectors = ["Store"] };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DiscoverLookupFilesResult>.Success>());
        Assert.That(result, Has.Property("Value").Property("Paths").Empty);
    }

    [Test]
    public void RejectsAnExistingNonSourceFile()
    {
        // Arrange
        var sut = CreateUseCase();
        var path = Path.Combine(root.FullName, "Readme.txt");
        File.WriteAllText(path, "Store");
        var request = new LookupRequest { Verb = "find", Path = path, Selectors = ["Store"] };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DiscoverLookupFilesResult>.Failure>());
        Assert.That(result, Has.Property("Error").Contains(path));
    }

    [Test]
    public void DirectoryLookupHonorsTestExclusionAndKeepsBothSourceLanguages()
    {
        // Arrange
        var sut = CreateUseCase();
        var csharp = Path.Combine(root.FullName, "App.cs");
        var visualBasic = Path.Combine(root.FullName, "Store.vb");
        File.WriteAllText(csharp, "");
        File.WriteAllText(visualBasic, "");
        File.WriteAllText(Path.Combine(root.FullName, "StoreTests.cs"), "");
        File.WriteAllText(Path.Combine(root.FullName, "App.csproj"), "");
        var request = new LookupRequest { Verb = "find", Path = root.FullName, Selectors = ["Store"], ExcludeTests = true };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DiscoverLookupFilesResult>.Success>());
        Assert.That(result, Has.Property("Value").Property("Paths").EqualTo(new List<string> { csharp, visualBasic }));
        Assert.That(result, Has.Property("Value").Property("Request").SameAs(request));
    }

    [TestCase("StoreTests.cs")]
    [TestCase("StoreTests.VB")]
    public void ExplicitFileOverridesDirectoryTestExclusion(string file)
    {
        // Arrange
        var sut = CreateUseCase();
        var path = Path.Combine(root.FullName, file);
        File.WriteAllText(path, "");
        var request = new LookupRequest { Verb = "find", Path = path, Selectors = ["Store"], ExcludeTests = true };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DiscoverLookupFilesResult>.Success>());
        Assert.That(result, Has.Property("Value").Property("Paths").EqualTo(new List<string> { path }));
    }

    private DiscoverLookupFilesUseCaseV2 CreateUseCase()
    {
        var testFileNames = new TestFileNames();
        var traversal = new FileTraversal(testFileNames);
        var settings = new ProjectSettings();

        return new DiscoverLookupFilesUseCaseV2(traversal, settings);
    }
}
