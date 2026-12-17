using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.Setup;

[TestFixture]
public class SetupCliTests
{
    private string _root = string.Empty;
    private string _project = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-setup-").FullName;
        _project = Directory.CreateDirectory(Path.Combine(_root, "Team's app")).FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview")]
    [TestCase("--help")]
    public async Task Setup_ReadOnlyModesCreateNoFiles(string mode)
    {
        var result = await TestCli.Run(_project, ["setup", mode], 0);

        Assert.That(result, Does.Contain(".agents").And.Not.Contain("AGENTS.md"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Setup_PreservesExistingInstructionsAndCanRunTwice(bool existing)
    {
        var path = Path.Combine(_project, "AGENTS.md");
        const string rules = "# Project\nKeep these instructions – こんにちは\n";
        if (existing)
        {
            File.WriteAllText(path, rules, Encoding.Unicode);
        }

        var output = await TestCli.Run(_root, ["setup", _project, "--apply"], 0);
        var skill = Path.Combine(_project, ".agents/skills/editbear");
        Assert.That(output, Does.Contain("Verified 1 written file"));
        var installed = File.ReadAllText(Path.Combine(skill, "SKILL.md"));
        var cli = Path.GetFullPath(TestCli.CliPath);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var fromHome = home.Length == 0 ? cli : Path.GetRelativePath(home, cli);
        var instructions = installed.Replace("''", "'");
        Assert.That(instructions, Does.Contain(cli).Or.Contain(fromHome));
        Assert.That(installed, Does.Not.Contain("CLAUDE_SKILL_DIR"));
        Assert.That(Directory.GetFileSystemEntries(skill), Has.Length.EqualTo(1));

        var rerun = await TestCli.Run(_project, ["setup", "--apply"], 0);
        Assert.That(rerun, Does.Contain("already configured"));
        Assert.That(File.Exists(path), Is.EqualTo(existing));
        if (existing)
        {
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(rules))));
        }

        Assert.That(Directory.GetFiles(_project, "*", SearchOption.AllDirectories), Has.Length.EqualTo(existing ? 2 : 1));
    }

    [Test]
    public async Task Setup_PreservesOtherSkillFiles()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_project, ".agents/skills/editbear/agents"));
        var custom = Path.Combine(folder.FullName, "notes.txt");
        File.WriteAllText(custom, "Project-specific settings");

        var output = await TestCli.Run(_project, ["setup", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllText(custom), Is.EqualTo("Project-specific settings"));
    }

    [TestCase(".agents", "Occupied")]
    [TestCase(".agents/skills/editbear/SKILL.md", "My customized skill")]
    public async Task Setup_RejectsConflictsBeforeWriting(string relative, string original)
    {
        var path = Path.Combine(_project, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, original);

        var error = await TestCli.Run(_project, ["setup", "--apply"], 1);

        Assert.That(error, Is.Not.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        Assert.That(Directory.GetFiles(_project, "*", SearchOption.AllDirectories), Has.Length.EqualTo(1));
    }
}
