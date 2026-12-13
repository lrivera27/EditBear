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

    [TestCase("replace", "--replace=1,2")]
    [TestCase("--between", "--between Left Right Text")]
    [TestCase("before", "--before Anchor Text")]
    [TestCase("add-method", "--add-method")]
    [TestCase("body", "--body")]
    public async Task Help_EditOperationPrintsOnlyItsSection(string operation, string expected)
    {
        var output = await TestCli.Run(_project, ["edit", "--help", operation], 0);

        Assert.That(output, Does.Contain(expected).And.Not.Contain("--properties").And.Not.Contain("## "));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [Test]
    public async Task Help_RejectsUnknownEditOperations()
    {
        var output = await TestCli.Run(_project, ["edit", "--help", "unknown"], 1);

        Assert.That(output, Does.Contain("edit --help").And.Not.Contain("--properties"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("edit", "--properties")]
    [TestCase("definitions", "definitions GetOrders Services")]
    [TestCase("callers", "callers GetOrders")]
    [TestCase("inspect", "inspect Order.cs Legacy.vb")]
    [TestCase("extract-enums", "Writes immediately")]
    public async Task Help_ShowsOnlyTheRequestedTopic(string command, string example)
    {
        var help = await TestCli.Run(_project, [command, "--help"], 0);

        Assert.That(help, Does.Contain(example).And.Not.Contain("steps:").And.Not.Contain("## "));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("add-dependency Service IClock")]
    [TestCase("rename Service.Load Fetch --apply")]
    [TestCase("extract-enums Orders.cs Status")]
    public async Task Help_AfterArgumentsShowsDetailsWithoutRunningTheCommand(string command)
    {
        var arguments = command.Split(' ').ToList();
        var expected = await TestCli.Run(_project, [arguments[0], "--help"], 0);
        var output = await TestCli.Run(_project, [.. arguments, "--help"], 0);

        Assert.That(output, Is.EqualTo(expected));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [Test]
    public async Task Help_RejectsAnUnknownCommand()
    {
        var output = await TestCli.Run(_project, ["unknown", "--help"], 1);

        Assert.That(output, Does.Contain("Unknown command"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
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
        Assert.That(output, Does.Contain("Verified 2 written files"));
        var installed = File.ReadAllText(Path.Combine(skill, "SKILL.md"));
        Assert.That(installed, Does.Contain(Path.GetFileName(TestCli.CliPath)).And.Not.Contain("CLAUDE_SKILL_DIR"));
        Assert.That(File.Exists(Path.Combine(skill, "agents/openai.yaml")), Is.True);

        var rerun = await TestCli.Run(_project, ["setup", "--apply"], 0);
        Assert.That(rerun, Does.Contain("already configured"));
        Assert.That(File.Exists(path), Is.EqualTo(existing));
        if (existing)
        {
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(rules))));
        }

        Assert.That(Directory.GetFiles(_project, "*", SearchOption.AllDirectories), Has.Length.EqualTo(existing ? 3 : 2));
    }

    [TestCase(".agents", "Occupied")]
    [TestCase(".agents/skills/editbear/SKILL.md", "My customized skill")]
    [TestCase(".agents/skills/editbear/agents/openai.yaml", "custom: true")]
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

    [Test]
    public async Task Help_ExamplesFollowRequestedOrderWithoutDetails()
    {
        var help = await TestCli.Run(_project, ["--help", "change-calls", "rename"], 0);

        var lines = help.ReplaceLineEndings("\n").TrimEnd().Split('\n');
        Assert.That(lines, Has.Length.EqualTo(2));
        Assert.That(lines[0], Does.StartWith("change-calls ").And.Contain("--argument").And.Contain("interface calls"));
        Assert.That(lines[1], Does.StartWith("rename ").And.Contain("once on the class"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("change-signature", "--add")]
    [TestCase("definitions", "definitions GetOrders Services")]
    [TestCase("callers", "callers GetOrders")]
    [TestCase("extract-enums", "Writes immediately")]
    public async Task Help_CompactExamplesKeepWarningsAndFilterSharedTopics(string topic, string expected)
    {
        var help = await TestCli.Run(_project, ["--help", topic], 0);

        Assert.That(help, Does.Contain(expected).And.Not.Contain("find GetOrders").And.Not.Contain("## "));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [Test]
    public async Task Help_RejectsUnknownExamplesWithoutInvokingCommands()
    {
        var output = await TestCli.Run(_project, ["--help", "rename", "Missing"], 1);

        Assert.That(output, Does.Contain("Unknown command"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }
}
