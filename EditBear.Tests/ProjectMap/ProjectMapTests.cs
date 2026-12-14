using NUnit.Framework;

namespace EditBear.Tests.ProjectMap;

[TestFixture]
public class ProjectMapTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-map-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task ListsDeclaredReferencesWithoutFollowingImportsOrEvaluatingProjects()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "src")).FullName;
        var output = Directory.CreateDirectory(Path.Combine(folder, "obj")).FullName;
        File.WriteAllText(Path.Combine(output, "Ignore.csproj"), "invalid");
        var worktree = Directory.CreateDirectory(Path.Combine(folder, ".claude/worktrees/feature")).FullName;
        File.WriteAllText(Path.Combine(worktree, "Other.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(folder, "Legacy.vbproj"), "<Project/>");
        File.WriteAllText(Path.Combine(folder, "App.csproj"), """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <Import Project="Missing.targets" />
              <ItemGroup>
                <ProjectReference Include="Legacy.vbproj" />
                <PackageReference Include="Example" Version="1.0" />
                <PackageReference Include="Example" Condition="false" />
              </ItemGroup>
            </Project>
            """);

        var report = await TestCli.Run(_root, ["map", "src"], 0);

        Assert.That(report.ReplaceLineEndings("\n").Trim(), Is.EqualTo(
            "App.csproj -> Legacy.vbproj | packages: Example\nLegacy.vbproj\nProjects: 2 (declared references only)"));
    }

    [TestCase("<Project>")]
    [TestCase("<!DOCTYPE Project SYSTEM 'missing'><Project/>")]
    public async Task RejectsMalformedProjectsAndDocumentTypes(string xml)
    {
        File.WriteAllText(Path.Combine(_root, "Test.csproj"), xml);
        var report = await TestCli.Run(_root, ["map"], 1);
        Assert.That(report, Does.Contain("Project inspection failed").And.Not.Contain("Projects:"));
    }
}
