using EditBear.Setup;
using NUnit.Framework;

namespace EditBear.Tests.Setup;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SetupCommandTests
{
    private readonly DirectoryInfo project = Directory.CreateTempSubdirectory("editbear-setup-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly SetupFactory factory = new();

    private string SkillPath => Path.Combine(project.FullName, ".agents", "skills", "editbear", "SKILL.md");

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        project.Delete(recursive: true);
    }

    [Test]
    public void PreviewDoesNotCreateTheSkillDirectory()
    {
        // Arrange
        var sut = factory.Create(output, error, true);

        // Act
        var status = sut.Run(["setup", project.FullName, "--preview"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.StartWith("Would create ").And.Not.Contain("Verified"));
        Assert.That(project.GetFileSystemInfos(), Is.Empty);
    }

    [Test]
    public void ApplyInstallsTheSkillAndPreservesProjectInstructions()
    {
        // Arrange
        var sut = factory.Create(output, error, true);
        var instructions = Path.Combine(project.FullName, "AGENTS.md");
        var sourceProject = ProjectPath();
        File.WriteAllText(instructions, "Project instructions");

        // Act
        var status = sut.Run(["setup", project.FullName, "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(instructions), Is.EqualTo("Project instructions"));
        Assert.That(File.ReadAllText(SkillPath), Does.Contain("name: editbear").And.Contain(sourceProject));
        Assert.That(output.ToString(), Does.StartWith("Verified 1 written file at ").And.Contain("installed the project skill"));
    }

    [Test]
    public void InstalledInstructionsGiveBatchExamplesWithoutRunningTheOverviewAtStartup()
    {
        // Arrange
        var sut = factory.Create(output, error, true);

        // Act
        var status = sut.Run(["setup", project.FullName, "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        var skill = File.ReadAllText(SkillPath);
        Assert.That(skill, Does.Contain("--next Tests/TaxTests.cs").And.Contain("rename Color.Red Crimson --preview"));
        Assert.That(skill, Does.Contain("--help edit rename").And.Not.Contain("dotnet $cli --help"));
        Assert.That(skill, Does.Contain("--help rename --rename --next --diff").And.Contain("--argument false --diff"));
    }

    [TestCase("--apply")]
    [TestCase("--preview")]
    public void ExistingInstallationIsReportedWithoutAnotherWrite(string mode)
    {
        // Arrange
        var setup = factory.Create(TextWriter.Null, error, false);
        setup.Run(["setup", project.FullName, "--apply"]);
        File.SetLastWriteTimeUtc(SkillPath, DateTime.UnixEpoch);
        var sut = factory.Create(output, error, true);

        // Act
        var status = sut.Run(["setup", project.FullName, mode]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.StartWith("EditBear already configured at ").And.Not.Contain("Verified"));
        Assert.That(File.GetLastWriteTimeUtc(SkillPath), Is.EqualTo(DateTime.UnixEpoch));
    }

    [TestCase("--apply")]
    [TestCase("--preview")]
    public void PreservesAnUnrecognizedSkill(string mode)
    {
        // Arrange
        var sut = factory.Create(output, error, true);
        Directory.CreateDirectory(Path.Combine(project.FullName, ".agents", "skills", "editbear"));
        File.WriteAllText(SkillPath, "Custom skill");

        // Act
        var status = sut.Run(["setup", project.FullName, mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("Preserving existing skill at "));
        Assert.That(File.ReadAllText(SkillPath), Is.EqualTo("Custom skill"));
    }

    [TestCase("--unknown")]
    [TestCase("preview")]
    public void RejectsAnInvalidModeBeforeCreatingFolders(string mode)
    {
        // Arrange
        var sut = factory.Create(output, error, false);

        // Act
        var status = sut.Run(["setup", project.FullName, mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("Use setup [folder] --preview or setup [folder] --apply."));
        Assert.That(project.GetFileSystemInfos(), Is.Empty);
    }

    private string ProjectPath([System.Runtime.CompilerServices.CallerFilePath] string file = "")
    {
        var tests = Path.GetDirectoryName(file) ?? string.Empty;
        var path = Path.GetFullPath(Path.Combine(tests, "..", "..", "EditBear.csproj"));

        return path.Replace("'", "''");
    }
}
