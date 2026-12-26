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
        var discoverFiles = new DiscoverFilesUseCase<DiscoverFilesRequest>(testFileNames);
        var inspectProjects = new InspectProjectsUseCase();
        var sut = new ProjectMapOrchestrator(discoverFiles, inspectProjects);
        var request = new DiscoverFilesRequest { ScanPath = root.FullName, ScanScope = SourceScope.Workspace };
        var build = root.CreateSubdirectory("obj");
        File.WriteAllText(Path.Combine(build.FullName, "Ignore.csproj"), "invalid");
        File.WriteAllText(Path.Combine(root.FullName, "Legacy.vbproj"), "<Project/>");
        File.WriteAllText(Path.Combine(root.FullName, "App.csproj"), """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <Import Project="Missing.targets" />
              <ItemGroup>
                <ProjectReference Include="Legacy.vbproj" />
                <PackageReference Include="Example" Condition="false" />
                <PackageReference Include="Example" Version="1.0" />
              </ItemGroup>
            </Project>
            """);

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ProjectMapResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Projects")
            .EqualTo(new List<string>
            {
                "App.csproj -> Legacy.vbproj | packages: Example",
                "Legacy.vbproj"
            }));
    }

    [TestCase("<Project>")]
    [TestCase("<!DOCTYPE Project SYSTEM 'missing'><Project/>")]
    public void RejectsMalformedProjectsAndDocumentTypes(string xml)
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "Test.csproj"), xml);

        // Act
        var status = sut.Run(["map", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("Project inspection failed."));
    }
}
