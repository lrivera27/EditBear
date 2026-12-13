using System.Text.RegularExpressions;
using NUnit.Framework;

namespace EditBear.Tests.Reporting;

[TestFixture]
public class WriteSummaryTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-summary-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    private void Write(string name, string text)
    {
        File.WriteAllText(Path.Combine(_root, name), text);
    }

    private async Task<string> Apply(List<string> arguments, string expected)
    {
        var output = await TestCli.Run(_root, ["--summary", .. arguments], 0);
        var lines = output.ReplaceLineEndings("\n").TrimEnd().Split('\n');
        Assert.That(lines.Count(line => line.Contains("🐻")), Is.EqualTo(1), output);
        Assert.That(lines[^1], Does.Match(@"^🐻 EditBear " + Regex.Escape(expected) + @" in (?:<1|[1-9]\d*) ms\.$"));
        return output;
    }

    [Test]
    public async Task Edit_UsesResolvedCountsAndKeepsOperandsPrivate()
    {
        Write("Job1.cs", "class Job1 { string Read() => \"private\"; }");
        Write("Job2.cs", "class Job2 { string Read() => \"private\" + \"private\"; }");

        var output = await Apply(["edit", "Job?.cs", "--in", "Read", "--replace=1,2", "\"private\"", "\"secret\"",
                "--next", "Job1.cs", "--in", "Read", "--replace", "\"secret\"", "\"final\"", "--apply"],
            "made 4 replacements in Read. Verified 2 files");

        Assert.That(output, Does.StartWith("Changed Job1.cs").And.Contain("Changed Job2.cs"));
        Assert.That(output, Does.Not.Contain("private").And.Not.Contain("secret").And.Not.Contain("final"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Job1.cs")), Does.Contain("\"final\""));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Job2.cs")), Does.Contain("\"secret\" + \"secret\""));
        Assert.That(Directory.GetFileSystemEntries(_root), Has.Length.EqualTo(2));
    }

    [TestCase("--apply", true)]
    [TestCase("--preview", true)]
    [TestCase("--apply", false)]
    public async Task Edit_GroupsExactFilenamesOnlyForSuccessfulSummaries(string mode, bool summary)
    {
        const string folder = "Order Lines";
        Directory.CreateDirectory(Path.Combine(_root, folder));
        var paths = new List<string> { "Tax.cs", "Item1.cs", "Item3.cs", "Base.Model.cs", "Item1.vb", "Item3.vb", "Item Four.vb" };
        var arguments = new List<string> { "edit" };
        if (summary)
        {
            arguments.Insert(0, "--summary");
        }

        foreach (var path in paths)
        {
            var relative = Path.Combine(folder, path);
            Write(relative, path.EndsWith(".cs") ? "class Item { int Rate = 25; }" : "Public Class Item\nDim Rate = 25\nEnd Class");
            arguments.Add(relative);
        }

        var output = await TestCli.Run(_root, [.. arguments, "--replace", "25", "50", mode], 0);
        var compact = summary && mode == "--apply";
        var label = mode == "--apply" ? "Changed" : "Would change";
        if (compact)
        {
            Assert.That(output, Does.Contain($"Changed .cs files in {folder}{Environment.NewLine}  Tax Item1 Item3 Base.Model"));
            Assert.That(output, Does.Contain("Verified 7 files").And.Not.Contain("Item2"));
        }

        foreach (var path in paths)
        {
            var relative = Path.Combine(folder, path);
            var listed = output.Contains($"{label} {relative}");
            Assert.That(listed, Is.EqualTo(!compact || path.EndsWith(".vb")), output);
            Assert.That(File.ReadAllText(Path.Combine(_root, relative)), Does.Contain(mode == "--apply" ? "50" : "25"));
        }
    }

    [TestCase("9 10 11 12", "Order{9..12}")]
    [TestCase("3 1 2", "Order{1..3}")]
    [TestCase("1 3 4", "Order1 Order3 Order4")]
    [TestCase("01 02 03", "Order01 Order02 Order03")]
    [TestCase("0 1 2147483648", "Order0 Order1 Order2147483648")]
    public async Task Summary_OnlyShortensCompleteNumberedSeries(string suffixes, string expected)
    {
        var paths = suffixes.Split(' ').Select(suffix => $"Order{suffix}.cs").ToList();
        foreach (var path in paths)
        {
            Write(path, "class Order { int Rate = 25; }");
        }

        var output = await Apply(["edit", .. paths, "--replace", "25", "50", "--apply"],
            $"made {paths.Count} replacements. Verified {paths.Count} files");

        Assert.That(output, Does.StartWith($"Changed .cs files{Environment.NewLine}  {expected}{Environment.NewLine}"));
        foreach (var path in paths)
        {
            Assert.That(File.ReadAllText(Path.Combine(_root, path)), Does.Contain("50"));
        }
    }

    [Test]
    public async Task Edit_GroupsMixedOperationsAcrossLanguages()
    {
        Write("Job.cs", "class Job\n{\n    int Read() => 10;\n}");
        Write("Step.vb", "Public Class StepItem\nEnd Class");

        await Apply(["edit", "Job.cs", "Step.vb", "--properties", "int Rank", "string Title", "--next",
            "Job.cs", "--in", "Read", "--replace", "10", "20", "--apply"],
            "added 4 properties and made 1 replacement. Verified 2 files");
    }

    [Test]
    public async Task Rename_ReportsTheResolvedMethodAndUses()
    {
        Write("Store.cs", "class Store { int Load(int x) => x; int Run() => Load(2); string Label => nameof(Load); }");

        await Apply(["rename", "Store.Load", "Fetch", "--apply"],
            "renamed Store.Load(int) to Fetch (1 call, 1 other use). Verified 1 file");
    }

    [Test]
    public async Task Implement_DistinguishesCreationFromVerification()
    {
        Write("IItem.cs", "namespace Stock; public interface IItem { int Rank { get; } }");
        var arguments = new List<string> { "--summary", "implement", "IItem.cs", "Item.cs", "Legacy.vb" };

        await Apply([.. arguments.Skip(1), "--apply", "--verify"], "created 2 classes with 2 properties. Verified 2 files");
        var check = await TestCli.Run(_root, [.. arguments, "--verify"], 0);

        Assert.That(check, Does.Contain("Exact match").And.Not.Contain("🐻"));
    }

    [TestCase(true, "1 file")]
    [TestCase(false, "2 files")]
    public async Task ExtractAll_CountsOnlyFilesWritten(bool reuse, string count)
    {
        const string source = "namespace Sample;\n\npublic class Line { }\n";
        Write("Items.cs", source);
        if (reuse)
        {
            Write("Line.cs", source);
        }

        await Apply(["extract-types", "--all", "Items.cs", "--apply"], $"extracted 1 type. Verified {count}");
    }

    [Test]
    public async Task Batch_CombinesDifferentActionsInOneLine()
    {
        Write("Items.cs", "namespace Sample;\n\npublic class Line { }\n");
        Write("Tax.cs", "class Tax { int Rate() => 10; }");
        Write("job.yaml", """
            steps:
              - extract-types:
                  from: Items.cs
                  names: [Line]
              - edit:
                  from: Tax.cs
                  find: '10'
                  replace: '15'
              - create-classes:
                  directory: Jobs
                  namespace: Sample
                  names: [Job, TaskItem]
            """);

        await Apply(["batch", "job.yaml", "--apply"],
            "made 1 replacement, extracted 1 type, and created 2 classes. Verified 5 files");
    }

    [TestCase("--preview", "10", 0)]
    [TestCase("--apply", "missing", 1)]
    public async Task NoVerifiedWrite_OmitsSuccessLine(string mode, string oldValue, int exitCode)
    {
        const string source = "class Job { int Rate() => 10; }";
        Write("Job.cs", source);

        var output = await TestCli.Run(_root, ["--summary", "edit", "Job.cs", "--replace", oldValue, "20", mode], exitCode);

        Assert.That(output, Does.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Job.cs")), Is.EqualTo(source));
    }

    [Test]
    public async Task Setup_InstallsFinalReplyGuidanceAndSkipsNoOp()
    {
        await Apply(["setup", "--apply"], "installed the project skill. Verified 2 files");

        var skill = File.ReadAllText(Path.Combine(_root, ".agents/skills/editbear/SKILL.md"));
        Assert.That(skill, Does.Contain("--summary edit").And.Contain("end the final reply").And.Not.Contain("Stopwatch"));
        var rerun = await TestCli.Run(_root, ["--summary", "setup", "--apply"], 0);
        Assert.That(rerun, Does.Not.Contain("🐻"));
    }

    [Test]
    public async Task InteractiveBatch_EndsEachApplyWithItsOwnSummary()
    {
        Write("Item.cs", "namespace Shop;\n\npublic class Line { }\n\npublic record Total();\n");
        const string step = "steps:\n  - extract-types:\n      from: Item.cs\n      names: [Line]\n:apply\n";
        var output = await TestCli.Run(_root, ["--summary", "batch", "--interactive"], 0, step + step.Replace("Line", "Total"));

        var lines = output.ReplaceLineEndings("\n").TrimEnd().Split('\n');
        Assert.That(lines.Count(line => line.StartsWith("🐻 EditBear extracted 1 type. Verified 2 files in ")), Is.EqualTo(2));
        Assert.That(lines[^1], Does.StartWith("🐻 EditBear"));
    }

    [Test]
    public async Task ExtractEnums_IncludesImmediateWrites()
    {
        Write("Order.cs", "namespace Store;\n\npublic enum OrderStatus\n{\n    New,\n}\n");

        await Apply(["extract-enums", "Order.cs", "OrderStatus"], "extracted 1 enum. Verified 2 files");
    }

    [TestCase("change-signature", "added a parameter to Store.Load and updated 1 call")]
    [TestCase("change-calls", "updated 1 call to Store.Load")]
    public async Task ChangeMethod_UsesTheVerifiedCallCount(string command, string action)
    {
        Write("Store.cs", "class Store { int Load(int id) => id; int Get() => Load(5); }");
        var options = command == "change-calls"
            ? new List<string> { "--argument", "1", "--replace", "5", "10" }
            : ["--add", "bool active", "--argument", "true"];

        await Apply([command, "Store.Load(int)", .. options, "--apply"], action + ". Verified 1 file");
    }

    [Test]
    public async Task PropertyWorkflow_ReportsThePropertyAndContract()
    {
        Write("Model.cs", "namespace Store; public class Model { public int Id { get; set; } }");
        Write("Dto.cs", "namespace Store; public class Dto { public int Id { get; set; } }");
        Write("Map.cs", "namespace Store; class Map { Dto Make(Model x) => new Dto { Id = x.Id }; }");

        await Apply(["propagate", "int Rank", "Model.cs", "Dto.cs", "--map", "Map.cs", "--apply"],
            "propagated Rank through the model, DTO and 1 mapping file. Verified 3 files");
        await Apply(["extract-interface", "Model.cs", "IModel.cs", "--apply"], "extracted interface IModel. Verified 2 files");
    }

    [Test]
    public async Task MoveMethod_ReportsTheMethodWithoutPaths()
    {
        Write("Store.cs", "class Store\n{\n    int Load() => 1;\n}");
        Write("Billing.cs", "class Billing\n{\n}");

        await Apply(["move-method", "Store.cs", "Store.Load()", "Billing.cs", "--apply"],
            "moved method Load. Verified 2 files");
    }

    [Test]
    public async Task Dependency_ReportsTheTargetAndPropagatedCalls()
    {
        Write("IClock.cs", "interface IClock { }");
        Write("Job.cs", "class Job\n{\n    static Job Make(IClock source) => new Job();\n}");

        await Apply(["add-dependency", "Job", "IClock", "--argument", "source", "--apply"],
            "added IClock to Job and updated 1 call. Verified 1 file");
    }
}
