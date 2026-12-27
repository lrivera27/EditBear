using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.ProjectMap;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ProjectMapCommandTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-map-");
    private readonly StringWriter output = new() { NewLine = "\n" };
    private readonly StringWriter error = new() { NewLine = "\n" };
    private readonly DiscoveryCommandFactory factory = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [Test]
    public void PrintsRelativePathsAndOnlyTheDeclaredReferenceGroups()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var src = root.CreateSubdirectory("src");
        File.WriteAllText(Path.Combine(root.FullName, "App.csproj"), """
            <Project>
              <ProjectReference Include="Z.vbproj" />
              <ProjectReference Include="A.csproj" />
              <PackageReference Include="Core" />
              <PackageReference Include="Other" />
            </Project>
            """);
        File.WriteAllText(Path.Combine(src.FullName, "Empty.vbproj"), "<Project/>");
        File.WriteAllText(Path.Combine(src.FullName, "Library.CSPROJ"), """
            <Project><PackageReference Include="Tools" /></Project>
            """);
        File.WriteAllText(Path.Combine(src.FullName, "Tools.vbproj"), """
            <Project><ProjectReference Include="Empty.vbproj" /></Project>
            """);
        var expected = "App.csproj -> Z.vbproj, A.csproj | packages: Core, Other\n" +
            "src/Empty.vbproj\n" +
            "src/Library.CSPROJ | packages: Tools\n" +
            "src/Tools.vbproj -> Empty.vbproj\n" +
            "Projects: 4 (declared references only)\n";

        // Act
        var status = sut.Run(["map", root.FullName]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        var lines = output
            .ToString()
            .Replace('\\', '/');

        Assert.That(lines, Is.EqualTo(expected));
    }

    [Test]
    public void EmptyWorkspaceReportsZeroProjects()
    {
        // Arrange
        var sut = factory.Create(null, output, error);

        // Act
        var status = sut.Run(["map", root.FullName]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Is.EqualTo("Projects: 0 (declared references only)\n"));
    }

    [Test]
    public void MissingWorkspaceReportsUsageWithoutAProjectCount()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var missing = Path.Combine(root.FullName, "missing");

        // Act
        var status = sut.Run(["map", missing]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.EqualTo("Usage: map [directory]\n"));
    }

    [TestCase("<Project>")]
    [TestCase("<!DOCTYPE Project SYSTEM 'missing'><Project/>")]
    public void RejectsMalformedProjectsAndDocumentTypesWithoutPrintingEarlierProjects(string xml)
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "App.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(root.FullName, "Test.csproj"), xml);

        // Act
        var status = sut.Run(["map", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("Project inspection failed."));
    }
}
