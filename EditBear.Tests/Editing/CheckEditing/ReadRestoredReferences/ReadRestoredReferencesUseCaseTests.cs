using System.Text.Json;
using System.Text.Json.Nodes;
using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.ReadRestoredReferences;

[NonParallelizable]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ReadRestoredReferencesUseCaseTests
{
    private const string PackagesVariable = "NUGET_PACKAGES";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private readonly string? previousPackages = Environment.GetEnvironmentVariable(PackagesVariable);
    private string Project => Path.Combine(root.FullName, "Test.csproj");
    private string Packages => Path.Combine(root.FullName, "packages");

    [SetUp]
    public void SetUp()
    {
        Environment.SetEnvironmentVariable(PackagesVariable, Packages);
        var obj = root.CreateSubdirectory("obj");
        var package = root.CreateSubdirectory("packages/library/1.0.0");
        File.WriteAllText(Project, "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(package.FullName, ".nupkg.metadata"), """{"contentHash":"same"}""");
        var cache = new { success = true, projectFilePath = Project };
        File.WriteAllText(Path.Combine(obj.FullName, "project.nuget.cache"), JsonSerializer.Serialize(cache));
    }

    [TearDown]
    public void TearDown()
    {
        Environment.SetEnvironmentVariable(PackagesVariable, previousPackages);
        root.Delete(recursive: true);
    }

    [Test]
    public void AcceptsARestoredPackageWithoutCompileAssets()
    {
        // Arrange
        var request = WithTarget("""{"type":"package"}""");
        var sut = new ReadRestoredReferencesUseCase([]);

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ProjectLibraries>.Success>());
    }

    [TestCase("""{"type":17}""")]
    [TestCase("""{"type":"package","compile":[]}""")]
    [TestCase("""{"type":"package","compile":false}""")]
    public void RejectsMalformedPackageFields(string target)
    {
        // Arrange
        var request = WithTarget(target);
        var sut = new ReadRestoredReferencesUseCase([]);

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Could not verify restored inputs."));
    }

    private ReadRestoredReferencesRequest WithTarget(string target)
    {
        var entry = new JsonObject { ["Library/1.0.0"] = JsonNode.Parse(target) };
        var library = new JsonObject { ["path"] = "library/1.0.0", ["sha512"] = "same" };
        var assets = new
        {
            version = 3,
            project = new { restore = new { packagesPath = Packages, projectPath = Project } },
            targets = new JsonObject { ["net10.0"] = entry },
            libraries = new JsonObject { ["Library/1.0.0"] = library }
        };
        File.WriteAllText(Path.Combine(root.FullName, "obj", "project.assets.json"), JsonSerializer.Serialize(assets));

        return new ReadRestoredReferencesRequest { Project = Project, Required = true };
    }
}
