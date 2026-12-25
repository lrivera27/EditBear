using NUnit.Framework;

namespace EditBear.Tests.Help;

[TestFixture]
public class HelpCliTests
{
    private string _project = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _project = Directory.CreateTempSubdirectory("editbear-help-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_project, recursive: true);
    }

    [TestCase("--help", 0)]
    [TestCase("help", 0)]
    [TestCase(null, 1)]
    public async Task Overview_UsesExpectedStreamAndPlatformLineEndings(string? option, int exitCode)
    {
        var arguments = option == null ? new List<string>() : [option];
        using var process = TestCli.Start(_project, arguments);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        process.StandardInput.Close();
        await process.WaitForExitAsync(timeout.Token);

        var output = option == null ? await stderr : await stdout;
        var unusedStream = option == null ? await stdout : await stderr;
        Assert.That(process.ExitCode, Is.EqualTo(exitCode));
        Assert.That(unusedStream, Is.Empty);

        Assert.That(output, Does.StartWith("Use --help").And.Contain("create-classes").And.Contain("--next").And.Contain("--then"));
        Assert.That(output, Is.EqualTo(output.ReplaceLineEndings()));
    }

    [TestCase("replace", "--replace=1,2")]
    [TestCase("--after", "--after Anchor Text")]
    [TestCase("properties", "Initializers are optional")]
    public async Task Help_LeadingHelpAcceptsAnEditOption(string operation, string expected)
    {
        var help = await TestCli.Run(_project, ["--help", "edit", operation], 0);
        var detail = await TestCli.Run(_project, ["edit", "--help", operation], 0);

        Assert.That(help, Is.EqualTo(detail).And.Contain(expected));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("edit --help in replace --in", "in", "replace")]
    [TestCase("edit --help --after body before", "before", "body")]
    [TestCase("edit --help --replace-total=12 --in=8", "replace-total", "in")]
    [TestCase("--help edit --replace=1,2 in", "replace", "in")]
    [TestCase("--help edit --rename --replace-comment=2 comments", "rename", "comments")]
    [TestCase("edit --help property --properties inject", "properties", "add-dependency")]
    public async Task Help_GroupsEditOptionsOnceInRequestedOrder(string arguments, string first, string second)
    {
        var left = await TestCli.Run(_project, ["edit", "--help", first], 0);
        var right = await TestCli.Run(_project, ["edit", "--help", second], 0);

        var output = await TestCli.Run(_project, arguments.Split(' ').ToList(), 0);

        Assert.That(output, Is.EqualTo(left + right));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("unknown")]
    [TestCase("--body=3")]
    [TestCase("--apply=8")]
    public async Task Help_ListsEditTopicsWithoutPrintingPartialDetails(string bad)
    {
        const string source = "class Cart { int Total() => 25; }";
        var path = Path.Combine(_project, "Cart.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_project, ["edit", "--help", "body", bad, "replace", "--apply"], 1);

        Assert.That(output, Does.Contain("Unknown edit operation").And.Contain("edit --help").And.Contain("replace-total"));
        Assert.That(output, Does.Not.Contain("edit Cart.cs").And.Not.Contain("--replace=1,2").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        Assert.That(Directory.GetFileSystemEntries(_project), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task Help_MultipleCommandsStillShowCompactExamples()
    {
        var help = await TestCli.Run(_project, ["--help", "edit", "rename"], 0);

        Assert.That(help, Does.StartWith("edit ").And.Contain("rename ").And.Not.Contain("--extract-lines"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("replace", "--replace=1,2")]
    [TestCase("--between", "--between Left Right Text")]
    [TestCase("before", "--before Anchor Text")]
    [TestCase("after", "MSYS2_ARG_CONV_EXCL='//'")]
    [TestCase("project-references", "obj/project.assets.json")]
    [TestCase("add-method", "--add-method")]
    [TestCase("body", "--body")]
    public async Task Help_EditOperationPrintsOnlyItsSection(string operation, string expected)
    {
        var output = await TestCli.Run(_project, ["edit", "--help", operation], 0);

        Assert.That(output, Does.Contain(expected).And.Not.Contain("--properties").And.Not.Contain("## "));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [Test]
    public async Task Help_RenameExampleChangesBothLocalsInEachFile()
    {
        var help = await TestCli.Run(_project, ["edit", "--help", "rename"], 0);
        var example = help.Split(Environment.NewLine).First();
        Assert.That(example, Does.StartWith("--summary edit A.cs B.cs --in Get "));

        const string body = "int Get(int n) { var size = n; var ok = size > 0; return ok ? size : 0; }";
        const string other = "int Other() { var size = 2; return size; }";
        var types = new List<string> { "A", "B" };
        foreach (var type in types)
        {
            var path = Path.Combine(_project, type + ".cs");
            File.WriteAllText(path, $"class {type} {{ {body} {other} }}");
        }

        var arguments = example.Split(' ').ToList();
        var result = await TestCli.Run(_project, arguments, 0);

        Assert.That(result, Does.Contain("renamed 4 locals").And.Contain("Verified 2 files"));
        var updated = body.Replace("size", "limit").Replace("ok", "valid");
        foreach (var type in types)
        {
            var path = Path.Combine(_project, type + ".cs");
            Assert.That(File.ReadAllText(path), Is.EqualTo($"class {type} {{ {updated} {other} }}"));
        }
    }

    [Test]
    public async Task Help_RejectsUnknownEditOperations()
    {
        var output = await TestCli.Run(_project, ["edit", "--help", "unknown"], 1);

        Assert.That(output, Does.Contain("edit --help").And.Not.Contain("--properties"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("rename", "--expect 8")]
    [TestCase("references", "Customer.Old*")]
    [TestCase("delete-files", "delete-files ")]
    [TestCase("move-file", "move-file ")]
    [TestCase("move-type", "--projects")]
    [TestCase("move-tests", "move-tests ")]
    [TestCase("edit", "--properties")]
    [TestCase("definitions", "definitions GetOrders Services")]
    [TestCase("callers", "callers GetOrders")]
    [TestCase("inspect", "inspect Order.cs Legacy.vb")]
    [TestCase("extract-enums", "Writes immediately")]
    [TestCase("create-classes", "create-classes Models")]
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

    [Test]
    public async Task Help_ExamplesShowEachTopicOnceInRequestedOrderWithoutDetails()
    {
        var help = await TestCli.Run(_project, ["--help", "change-calls", "rename", "change-calls"], 0);

        var lines = help.ReplaceLineEndings("\n").TrimEnd().Split('\n');
        Assert.That(lines, Has.Length.EqualTo(2));
        Assert.That(lines[0], Does.StartWith("change-calls ").And.Contain("--argument").And.Contain("interface calls"));
        Assert.That(lines[1], Does.StartWith("rename ").And.Contain("once on the class"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("callers", "--count")]
    [TestCase("edit", "--in=8")]
    [TestCase("implement", "--constructor")]
    [TestCase("implement", "--method")]
    [TestCase("change-signature", "--add")]
    [TestCase("change-signature", "--group verbose")]
    [TestCase("change-signature", "--thread token --from CancellationToken.None")]
    [TestCase("add-dependency", "--shared Config")]
    [TestCase("add-dependency", "--shared Config --create --context")]
    [TestCase("add-dependency", "--test-usage read write")]
    [TestCase("add-dependency", "--fixture ConfigTests APP_SETTING")]
    [TestCase("propagate", "--set View.Price")]
    [TestCase("propagate", "--map-all")]
    [TestCase("definitions", "definitions GetOrders Services")]
    [TestCase("callers", "callers GetOrders")]
    [TestCase("extract-enums", "Writes immediately")]
    [TestCase("create-classes", "create-classes Models")]
    public async Task Help_CompactExamplesKeepWarningsAndFilterSharedTopics(string topic, string expected)
    {
        var help = await TestCli.Run(_project, ["--help", topic], 0);

        Assert.That(help, Does.Contain(expected).And.Not.Contain("find GetOrders").And.Not.Contain("## "));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [Test]
    public async Task Help_CompactInspectKeepsTypedLookupAndLeavesAdvancedExamplesInDetails()
    {
        var examples = await TestCli.Run(_project, ["--help", "inspect"], 0);
        var details = await TestCli.Run(_project, ["inspect", "--help"], 0);

        Assert.That(examples, Does.Contain("inspect Order.cs Legacy.vb").And.Contain("'Load(Integer)' --around"));
        Assert.That(examples, Does.Not.Contain("--next").And.Not.Contain("--outline"));
        Assert.That(details, Does.StartWith(examples).And.Contain("--next").And.Contain("--outline"));
    }

    [Test]
    public async Task Help_RejectsUnknownExamplesWithoutInvokingCommands()
    {
        var output = await TestCli.Run(_project, ["--help", "rename", "Missing"], 1);

        Assert.That(output, Does.Contain("Unknown command"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [TestCase("help --help", "install --help")]
    [TestCase("help install", ".claude/skills/editbear")]
    [TestCase("--help install", ".claude/skills/editbear")]
    [TestCase("help inspect", "inspect Program.cs --around")]
    [TestCase("help inspect", "--comments")]
    [TestCase("edit --help replace-comment", "--replace-comment")]
    [TestCase("edit --help check", "nearest .csproj")]
    [TestCase("inject --help", "inject Job IClock")]
    [TestCase("--help inject", "inject Job IClock")]
    [TestCase("edit --help inject", "--add-dependency")]
    public async Task Help_ProvidesRunnableExamplesWithoutWritingFiles(string command, string example)
    {
        var help = await TestCli.Run(_project, command.Split(' ').ToList(), 0);

        Assert.That(help, Does.Contain(example));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }

    [Test]
    public async Task Install_DirectsUsersToInstructionsWithoutInstalling()
    {
        var error = await TestCli.Run(_project, ["install"], 1);

        Assert.That(error, Does.Contain("install --help"));
        Assert.That(Directory.GetFileSystemEntries(_project), Is.Empty);
    }
}
