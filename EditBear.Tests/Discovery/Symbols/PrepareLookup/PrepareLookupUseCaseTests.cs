using EditBear.Discovery;
using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols.PrepareLookup;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class PrepareLookupUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-prepare-lookup-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void RejectsExplicitProjectsForSearchesBeforeCheckingThePath()
    {
        // Arrange
        var sut = CreateUseCase();
        var request = new LookupRequest { Verb = "find", Selectors = ["Load"], Project = "Missing.csproj" };
        var input = new DiscoverFilesResult<LookupRequest> { Request = request, Files = [] };

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<PrepareLookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Only definition accepts an explicit project."));
    }

    [Test]
    public void QualifiedSearchReadsProjectSettingsAndReturnsOnlySourcePaths()
    {
        // Arrange
        var sut = CreateUseCase();
        var source = new FileInfo(Path.Combine(root.FullName, "Store.cs"));
        var project = new FileInfo(Path.Combine(root.FullName, "Store.csproj"));
        File.WriteAllText(project.FullName, "<Project><PropertyGroup><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
        var request = new LookupRequest { Verb = "callers", Selectors = ["Store.Load"] };
        var input = new DiscoverFilesResult<LookupRequest> { Request = request, Files = [source, project] };

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("ImplicitUsings").True);
        Assert.That(result, Has
            .Property("Value")
            .Property("Paths")
            .EqualTo(new List<string> { source.FullName }));
    }

    [Test]
    public void EmptySelectionReturnsAnEmptySourceList()
    {
        // Arrange
        var sut = CreateUseCase();
        var request = new LookupRequest { Verb = "find", Selectors = ["Store"] };
        var input = new DiscoverFilesResult<LookupRequest> { Request = request, Files = [] };

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<PrepareLookupResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Paths").Empty);
    }

    [Test]
    public void BareNamesKeepBothLanguagesWithoutOpeningTheProject()
    {
        // Arrange
        var sut = CreateUseCase();
        var csharp = new FileInfo(Path.Combine(root.FullName, "Store.cs"));
        var visualBasic = new FileInfo(Path.Combine(root.FullName, "App.vb"));
        var missing = new FileInfo(Path.Combine(root.FullName, "Missing.csproj"));
        var request = new LookupRequest { Verb = "find", Selectors = ["Store"] };
        var input = new DiscoverFilesResult<LookupRequest> { Request = request, Files = [csharp, visualBasic, missing] };

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Paths")
            .EqualTo(new List<string> { csharp.FullName, visualBasic.FullName }));
        Assert.That(result, Has
            .Property("Value")
            .Property("Request")
            .SameAs(request));
    }

    private PrepareLookupUseCase CreateUseCase()
    {
        var settings = new ProjectSettings();
        var projects = new ProjectDiscovery(settings);

        return new PrepareLookupUseCase(settings, projects);
    }
}
