using System.Text.Json;
using System.Text.Json.Nodes;
using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.CheckEditProjects;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SnapshotReferencesTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-reference-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCase("[null]")]
    [TestCase("[\"library.dll\"]")]
    [TestCase("[{}, 1]")]
    [TestCase("[{\"Filename\":\"System\",\"Extension\":\".dll\",\"FrameworkReferenceName\":\"Microsoft.NETCore.App\"},false]")]
    public void RejectsNonObjectEntriesInReferenceList(string entries)
    {
        // Arrange
        var project = Path.Combine(root.FullName, "Test.csproj");
        var binary = root.CreateSubdirectory("bin/Release/net10.0");
        var obj = root.CreateSubdirectory("obj");
        var target = Path.Combine(binary.FullName, "Test.dll");
        File.WriteAllText(project, "<Project />");
        File.WriteAllText(target, "");
        var snapshot = new
        {
            Properties = new { TargetPath = target, MSBuildProjectFullPath = project },
            Items = new { ReferencePath = JsonNode.Parse(entries) }
        };
        File.WriteAllText(Path.Combine(obj.FullName, "EditBear.references.json"), JsonSerializer.Serialize(snapshot));
        var sut = new SnapshotReferences();

        // Act
        var result = sut.Read(project);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Refresh obj/EditBear.references.json using a successful build."));
    }
}
