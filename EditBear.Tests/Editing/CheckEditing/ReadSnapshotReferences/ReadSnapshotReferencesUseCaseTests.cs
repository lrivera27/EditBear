using System.Text.Json;
using System.Text.Json.Nodes;
using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.ReadSnapshotReferences;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ReadSnapshotReferencesUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-reference-");

    private string Project => Path.Combine(root.FullName, "Test.csproj");
    private string Snapshot => Path.Combine(root.FullName, "obj", "EditBear.references.json");
    private string Target => Path.Combine(root.FullName, "bin", "Release", "net10.0", "Test.dll");

    [SetUp]
    public void SetUp()
    {
        root.CreateSubdirectory("bin/Release/net10.0");
        root.CreateSubdirectory("obj");
        File.WriteAllText(Project, "<Project />");
        File.WriteAllText(Target, "");
    }

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCase("[null]")]
    [TestCase("[\"library.dll\"]")]
    [TestCase("[{}, 1]")]
    [TestCase("[{\"Filename\":\"System\",\"Extension\":\".dll\",\"FrameworkReferenceName\":\"Microsoft.NETCore.App\"},false]")]
    [TestCase("[{\"Filename\":false,\"Extension\":\".dll\"}]")]
    [TestCase("[{\"Filename\":\"Library\",\"Extension\":123}]")]
    [TestCase("[{\"Filename\":\"Library\",\"Extension\":\".dll\",\"FrameworkReferenceName\":{}}]")]
    public void RejectsMalformedEntriesInReferenceList(string entries)
    {
        // Arrange
        var snapshot = new
        {
            Properties = new { TargetPath = Target, MSBuildProjectFullPath = Project },
            Items = new { ReferencePath = JsonNode.Parse(entries) }
        };
        File.WriteAllText(Snapshot, JsonSerializer.Serialize(snapshot));
        var sut = new ReadSnapshotReferencesUseCase();

        // Act
        var result = sut.Execute(Project);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Refresh obj/EditBear.references.json using a successful build."));
    }

    [TestCase("")]
    [TestCase("\0")]
    [TestCase("../Other.dll")]
    public void RejectsUnrecognizedOutputPathsBeforeOpeningThem(string target)
    {
        // Arrange
        var snapshot = new
        {
            Properties = new { TargetPath = target, MSBuildProjectFullPath = Project },
            Items = new { ReferencePath = new[] { new { Filename = "System", Extension = ".dll" } } }
        };
        File.WriteAllText(Snapshot, JsonSerializer.Serialize(snapshot));
        var sut = new ReadSnapshotReferencesUseCase();

        // Act
        var result = sut.Execute(Project);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Refresh obj/EditBear.references.json using a successful build."));
    }

    [TestCase("MSBuildProjectFullPath")]
    [TestCase("TargetFramework")]
    [TestCase("TargetPath")]
    public void RejectsNonStringProjectFields(string field)
    {
        // Arrange
        var properties = new JsonObject { ["TargetPath"] = Target, ["MSBuildProjectFullPath"] = Project };
        properties[field] = false;
        var entry = new { Filename = "System", Extension = ".dll", FrameworkReferenceName = "Microsoft.NETCore.App" };
        var snapshot = new { Properties = properties, Items = new { ReferencePath = new[] { entry } } };
        File.WriteAllText(Snapshot, JsonSerializer.Serialize(snapshot));
        var sut = new ReadSnapshotReferencesUseCase();

        // Act
        var result = sut.Execute(Project);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Refresh obj/EditBear.references.json using a successful build."));
    }
}
