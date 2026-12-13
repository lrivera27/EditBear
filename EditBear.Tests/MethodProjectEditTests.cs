using NUnit.Framework;

namespace EditBear.Tests;

[TestFixture]
public class MethodProjectEditTests
{
    private const string Contract = "interface IStore { int Load(int key); }";
    private const string Implementation = "class Store : IStore { public int Load(int id) => id; int Run() => Load(25); }";
    private const string Caller = "class Page { int Get(IStore s) => s.Load(/* first */ 25) + new Store().Load(30); }";
    private const string Decoys = " // Load(25)\nclass Text { string Name = \"Load(25)\"; }";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-method-").FullName;
        File.WriteAllText(Path.Combine(_directory, "Store.cs"), Implementation);
        File.WriteAllText(Path.Combine(_directory, "IStore.cs"), Contract);
        File.WriteAllText(Path.Combine(_directory, "Page.cs"), Caller + Decoys);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private void CheckFiles(string implementation = Implementation, string contract = Contract, string caller = Caller)
    {
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Store.cs")), Is.EqualTo(implementation));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "IStore.cs")), Is.EqualTo(contract));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Page.cs")), Is.EqualTo(caller + Decoys));
    }

    [TestCase("Store.Load", "--apply")]
    [TestCase("Store.Load(int)", "--preview")]
    public async Task Rename_UpdatesDeclarationContractAndDirectCalls(string selector, string mode)
    {
        var output = await TestCli.Run(_directory, ["rename", selector, "Fetch", mode], 0);

        Assert.That(output, Does.Contain("declarations: 2, call sites: 3").And.Contain("Scope includes IStore callers"));
        Assert.That(output.Contains("Verified 3 written files"), Is.EqualTo(mode == "--apply"));
        var name = mode == "--apply" ? "Fetch" : "Load";
        CheckFiles(Implementation.Replace("Load", name), Contract.Replace("Load", name), Caller.Replace("Load", name));
    }

    [TestCase("--apply")]
    [TestCase("--preview")]
    public async Task ChangeCalls_UpdatesOnlyExactMatches(string mode)
    {
        var output = await TestCli.Run(_directory, ["change-calls", "Store.Load(int)",
            "--argument", "1", "--replace", "25", "50", mode], 0);

        Assert.That(output, Does.Contain("declarations: 0, call sites: 2").And.Contain("Scope includes IStore callers"));
        Assert.That(output.Contains("Verified 2 written files"), Is.EqualTo(mode == "--apply"));
        var value = mode == "--apply" ? "50" : "25";
        CheckFiles(Implementation.Replace("25", value), Contract, Caller.Replace("25", value));
    }

    [TestCase("string", "\"old\"", "\"new\"")]
    [TestCase("bool", "false", "true")]
    [TestCase("int", "25", "50")]
    public async Task ChangeCalls_MatchesByPositionAndSpellingWithinRoot(string type, string from, string to)
    {
        var root = Directory.CreateDirectory(Path.Combine(_directory, "App")).FullName;
        var path = Path.Combine(root, "Job.cs");
        var source = $"class Job {{ static void Load({type} a, {type} b) {{ }} void Run({type} other) "
            + $"{{ Job.Load({from}, {from}); Load({from}, other); }} }}";
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["change-calls", $"Job.Load({type},{type})",
            "--argument", "2", "--replace", from, to, "--root", "App", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace($", {from})", $", {to})")));
        CheckFiles();
    }

    [TestCase("class")]
    [TestCase("Dispose")]
    [TestCase("get_Title")]
    [TestCase("Store")]
    [TestCase("Fetch\u200c")]
    [TestCase("Fetch;")]
    [TestCase("")]
    public async Task Rename_RefusesConflictingOrInvalidNames(string name)
    {
        await TestCli.Run(_directory, ["rename", "Store.Load", name, "--apply"], 1);
        CheckFiles();
    }

    [TestCase("0", "25", "50")]
    [TestCase("2", "25", "50")]
    [TestCase("1", "025", "50")]
    [TestCase("1", "25", "25")]
    [TestCase("1", "25", "false")]
    [TestCase("1", "25", "50, 10")]
    public async Task ChangeCalls_RefusesInvalidOrUnmatchedReplacements(string position, string from, string to)
    {
        await TestCli.Run(_directory, ["change-calls", "Store.Load(int)",
            "--argument", position, "--replace", from, to, "--apply"], 1);
        CheckFiles();
    }

    [TestCase("class Other { int Load(string s) => 1; }", "class Other { int Load(string s) => 1; }")]
    [TestCase("class Other { string Name = nameof(IStore.Load); }", "class Other { string Name = nameof(IStore.Fetch); }")]
    public async Task ProjectEdits_ResolveUnrelatedMethodsAndNameOf(string source, string expected)
    {
        var path = Path.Combine(_directory, "Other.cs");
        File.WriteAllText(path, source);
        await TestCli.Run(_directory, ["change-calls", "Store.Load(int)",
            "--argument", "1", "--replace", "25", "50", "--apply"], 0);
        CheckFiles(Implementation.Replace("25", "50"), Contract, Caller.Replace("25", "50"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["rename", "Store.Load", "Fetch", "--apply"], 0);

        CheckFiles(Implementation.Replace("Load", "Fetch").Replace("25", "50"), Contract.Replace("Load", "Fetch"),
            Caller.Replace("Load", "Fetch").Replace("25", "50"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("class Other { int Run(dynamic s) => s.Load(25); }")]
    [TestCase("Return s.LOAD(25)", "Legacy.vb")]
    public async Task BothCommands_RefuseAmbiguousReferencesBeforeWriting(string source, string file = "Other.cs")
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);
        await TestCli.Run(_directory, ["rename", "Store.Load", "Fetch", "--apply"], 1);
        await TestCli.Run(_directory, ["change-calls", "Store.Load(int)",
            "--argument", "1", "--replace", "25", "50", "--apply"], 1);
        CheckFiles();
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Rename_AllowsAnExistingUnrelatedMember()
    {
        await TestCli.Run(_directory, ["rename", "Store.Load", "Get", "--apply"], 0);

        CheckFiles(Implementation.Replace("Load", "Get"), Contract.Replace("Load", "Get"), Caller.Replace("Load", "Get"));
    }
}
