using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.ProjectMap;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ProjectMapTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-map-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ListsDeclaredReferencesWithoutEvaluatingImportsOrConditions()
    {
        // Arrange
        var testFileNames = new TestFileNames();
        var discoverFiles = new DiscoverFilesUseCase(testFileNames);
        var parseArguments = new ParseProjectMapArgumentsUseCase();
        var readProjects = new ReadProjectsUseCase();
        var sut = new ProjectMapOrchestrator(parseArguments, discoverFiles, readProjects);
        var build = root.CreateSubdirectory("obj");
        File.WriteAllText(Path.Combine(build.FullName, "Ignore.csproj"), "invalid");
        File.WriteAllText(Path.Combine(root.FullName, "Legacy.vbproj"), "<Project/>");
        File.WriteAllText(Path.Combine(root.FullName, "App.csproj"), """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <Import Project="Missing.targets" />
              <ItemGroup>
                <ProjectReference Include="Legacy.vbproj" />
                <ProjectReference Include="Legacy.vbproj" />
                <PackageReference Include="Example" Condition="false" />
                <PackageReference Include="Second" Version="1.0" />
                <PackageReference Include="Second" Version="2.0" />
                <PackageReference Update="Other" />
              </ItemGroup>
            </Project>
            """);
        var expected = new List<MappedProject>
        {
            new()
            {
                RelativePath = "App.csproj",
                ProjectReferences = ["Legacy.vbproj"],
                PackageReferences = ["Example", "Second"]
            },
            new() { RelativePath = "Legacy.vbproj" }
        };

        // Act
        var result = sut.Orchestrate(["map", root.FullName]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ProjectMapResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Projects")
            .EqualTo(expected)
            .UsingPropertiesComparer());
    }
}
