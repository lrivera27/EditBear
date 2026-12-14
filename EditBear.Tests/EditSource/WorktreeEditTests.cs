using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class WorktreeEditTests
{
    private const string Model = "class Store { public int Read() => Limit.Value; }";
    private const string Legacy = "Class Item\n    Public Const Limit As Integer = 25\nEnd Class";
    private string _root = string.Empty;
    private string _client = string.Empty;
    private string _green = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-worktrees-").FullName;
        _client = CreateProject("Client");
        _green = CreateProject("Green Branch");
        File.WriteAllText(Path.Combine(_green, "Legacy.vb"), Legacy);
    }

    private string CreateProject(string name)
    {
        var folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(folder, "Models"));
        File.WriteAllText(Path.Combine(folder, ".git"), "gitdir: ../repo.git/worktrees/" + name);
        File.WriteAllText(Path.Combine(folder, "Store.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(folder, "Models/Store.cs"), Model);
        File.WriteAllText(Path.Combine(folder, "Limit.cs"), "class Limit { public const int Value = 25; }");
        return folder;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task Edit_PlansAbsoluteAndRelativeTargetsSeparatelyAndReportsInRequestOrder(string mode)
    {
        var other = Path.Combine(_green, "Models/Store.cs");
        var local = Path.Combine(_client, "Models/Store.cs");
        const string relative = "../Green Branch/Legacy.vb";
        var result = await TestCli.Run(_client, ["--summary", "edit", other, "--in", "Read", "--replace", "Limit.Value", "30",
            "--next", relative, "--replace", "25", "31",
            "--next", "Models/Store.cs", "--replace", "Limit.Value", "32",
            "--next", "../Green Branch/Models/Store.cs", "--replace", "30", "33", mode], 0);

        var label = mode == "--apply" ? "Changed" : "Would change";
        var lines = result.Replace('\\', '/').ReplaceLineEndings("\n");
        Assert.That(lines, Does.StartWith($"{label} ../Green Branch/Models/Store.cs\n{label} {relative}\n{label} Models/Store.cs\n"));
        var apply = mode == "--apply";
        Assert.That(File.ReadAllText(other), Is.EqualTo(apply ? Model.Replace("Limit.Value", "33") : Model));
        Assert.That(File.ReadAllText(local), Is.EqualTo(apply ? Model.Replace("Limit.Value", "32") : Model));
        Assert.That(File.ReadAllText(Path.Combine(_green, "Legacy.vb")), Is.EqualTo(apply ? Legacy.Replace("25", "31") : Legacy));
        Assert.That(lines.Contains("Verified 3 files"), Is.EqualTo(apply));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task Edit_ChecksTheDestinationAndBlocksAllWritesOnALateProjectError(string mode)
    {
        var start = Directory.CreateDirectory(Path.Combine(_root, "Plain")).FullName;
        var original = File.ReadAllText(Path.Combine(_green, "Limit.cs"));
        var result = await TestCli.Run(start, ["edit", "../Client/Models/Store.cs", "--replace", "Limit.Value", "30",
            "--next", "../Green Branch/Legacy.vb", "--replace", "25", "31",
            "--next", "../Green Branch/Limit.cs", "--replace", "Value", "Renamed", mode], 1);

        Assert.That(result, Does.Contain("CS0117").And.Contain("Green Branch").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(Path.Combine(_client, "Models/Store.cs")), Is.EqualTo(Model));
        Assert.That(File.ReadAllText(Path.Combine(_green, "Limit.cs")), Is.EqualTo(original));
        Assert.That(File.ReadAllText(Path.Combine(_green, "Legacy.vb")), Is.EqualTo(Legacy));
    }

    [Test]
    public async Task Edit_IgnoresBrokenStartingProjectAndChecksCombinedChangesInTheDestination()
    {
        File.WriteAllText(Path.Combine(_client, "Broken.cs"), "class Broken {");
        await TestCli.Run(_client, ["edit", "--check", "../Green Branch/Limit.cs", "--replace", "Value", "Max",
            "--next", "../Green Branch/Models/Store.cs", "--replace", "Limit.Value", "Limit.Max", "--apply"], 0);

        Assert.That(File.ReadAllText(Path.Combine(_green, "Limit.cs")), Does.Contain("int Max = 25"));
        Assert.That(File.ReadAllText(Path.Combine(_green, "Models/Store.cs")), Does.Contain("Limit.Max"));
        Assert.That(File.ReadAllText(Path.Combine(_client, "Models/Store.cs")), Is.EqualTo(Model));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Edit_LooseFilesInAnotherCheckoutDoNotBorrowTheParentProject(bool check)
    {
        File.WriteAllText(Path.Combine(_client, "Broken.cs"), "class Broken {");
        var nested = Directory.CreateDirectory(Path.Combine(_client, "trees/blue")).FullName;
        File.WriteAllText(Path.Combine(nested, ".git"), "gitdir: ../.git/worktrees/blue");
        var source = Path.Combine(nested, "Item.cs");
        File.WriteAllText(source, "class Item { int Count = 1; }");
        var arguments = new List<string> { "edit" };
        if (check)
        {
            arguments.Add("--check");
        }

        arguments.AddRange(["trees/blue/Item.cs", "--replace", "1", "2", "--apply"]);
        await TestCli.Run(_client, arguments, 0);
        Assert.That(File.ReadAllText(source), Is.EqualTo("class Item { int Count = 2; }"));
    }

    [Test]
    public async Task Edit_UsesTheSelectedLooseFileWhenBindingLocalsAcrossRoots()
    {
        var loose = Directory.CreateDirectory(Path.Combine(_root, "Scratch")).FullName;
        var file = Path.Combine(loose, "Store.cs");
        File.WriteAllText(file, "class Store { int Read() { int size = 2; return size; } }");

        await TestCli.Run(_client, ["edit", file, "--in", "Read", "--rename", "size", "count", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Does.Contain("int count = 2; return count;"));
        Assert.That(File.ReadAllText(Path.Combine(_client, "Models/Store.cs")), Is.EqualTo(Model));
    }

    [Test]
    public async Task Edit_ChecksOnlyTheNearestProjectWhileRefactorsCanStillIncludeNestedCallers()
    {
        var child = Directory.CreateDirectory(Path.Combine(_green, "Tests")).FullName;
        File.WriteAllText(Path.Combine(child, "Tests.csproj"), "<Project/>");
        var file = Path.Combine(child, "Test.cs");
        File.WriteAllText(file, "class Broken {");

        await TestCli.Run(_client, ["edit", "../Green Branch/Models/Store.cs", "--replace", "Limit.Value", "30", "--apply"], 0);
        Assert.That(File.ReadAllText(Path.Combine(_green, "Models/Store.cs")), Is.EqualTo(Model.Replace("Limit.Value", "30")));
        Assert.That(File.ReadAllText(file), Is.EqualTo("class Broken {"));

        File.WriteAllText(file, "class Test { int Go(Store store) => store.Read(); }");
        await TestCli.Run(_client, ["rename", "Store.Read", "Fetch", "--root", _green, "--apply"], 0);
        Assert.That(File.ReadAllText(file), Does.Contain("store.Fetch()"));
    }

    [Test]
    public async Task Edit_VerifiesCommentsWithoutLoadingOtherFilesUnlessExplicitlyChecked()
    {
        var broken = Path.Combine(_green, "Broken.cs");
        File.WriteAllText(broken, "class Broken {");
        var path = Path.Combine(_green, "Limit.cs");
        File.WriteAllText(path, "class Limit {} // First");
        await TestCli.Run(_client, ["edit", path, "--replace-comment", "First", "Next", "--apply"], 0);

        var error = await TestCli.Run(_client, ["edit", "--check", path, "--replace-comment", "Next", "Last", "--apply"], 1);

        Assert.That(error, Does.Contain("Broken.cs"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("class Limit {} // Next"));
    }

    [Test]
    public async Task Refactor_UsesTheUpdatedMethodNameForCommentEditsInAnotherCheckout()
    {
        var target = Path.Combine(_green, "Models/Store.cs");
        const string original = "class Store {\n    /// <summary>Read the value</summary>\n    public int Read() => 1;\n}";
        File.WriteAllText(target, original);
        var result = await TestCli.Run(_client, ["refactor", "rename", "Store.Read", "Fetch",
            "--then", "edit", "Models/Store.cs", "--in", "Fetch()", "--replace-comment", "Read", "Fetch",
            "--root", "../Green Branch", "--apply"], 0);

        Assert.That(result, Does.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllText(target), Is.EqualTo(original.Replace("Read", "Fetch")));
        Assert.That(File.ReadAllText(Path.Combine(_client, "Models/Store.cs")), Is.EqualTo(Model));
    }
}
