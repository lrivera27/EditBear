using NUnit.Framework;

namespace EditBear.Tests.Refactor;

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

    [TestCase("--apply")]
    [TestCase("--preview")]
    public async Task ChangeSignature_CombinesOriginalParametersCallsAndRename(string mode)
    {
        var page = "class View { int Run(IStore s) => s.Load(key: 25); string Name => nameof(IStore.Load); }";
        var path = Path.Combine(_directory, "View.cs");
        File.WriteAllText(path, page);

        var output = await TestCli.Run(_directory, ["--summary", "change-signature", "Store.Load(int)",
            "--add", "bool active", "--argument", "false", "--replace-argument", "1", "25", "50",
            "--rename-method", "Fetch", mode], 0);

        if (mode == "--preview")
        {
            CheckFiles();
            Assert.That(File.ReadAllText(path), Is.EqualTo(page));
            Assert.That(output, Does.Contain("declarations: 2, call sites: 4, other uses: 1, replaced arguments: 3").And.Not.Contain("🐻"));
            return;
        }

        CheckFiles("class Store : IStore { public int Fetch(int id, bool active) => id; int Run() => Fetch(50, false); }",
            "interface IStore { int Fetch(int key, bool active); }",
            "class Page { int Get(IStore s) => s.Fetch(/* first */ 50, false) + new Store().Fetch(30, false); }");
        Assert.That(File.ReadAllText(path), Is.EqualTo(
            "class View { int Run(IStore s) => s.Fetch(key: 50, active: false); string Name => nameof(IStore.Fetch); }"));
        Assert.That(output, Does.Contain("renamed Store.Load(int) to Fetch (2 declarations, 4 calls, 1 other use)"));
        Assert.That(output, Does.Contain("added parameter active and replaced 3 arguments").And.Contain("Verified 4 files"));
    }

    [TestCase("Run", "1", "25", "50", "existing identifier")]
    [TestCase("Fetch", "1", "99", "50", "No call sites")]
    [TestCase("Fetch", "2", "25", "50", "one-based")]
    [TestCase("Fetch", "1", "25", "true", "matching the parameter type")]
    [TestCase("void", "1", "25", "50", "valid new identifier")]
    public async Task ChangeSignature_RefusesTheWholeCombinationOnFailure(
        string name,
        string position,
        string from,
        string to,
        string failure)
    {
        var output = await TestCli.Run(_directory, ["--summary", "change-signature", "Store.Load(int)",
            "--add", "bool active", "--argument", "false", "--rename-method", name,
            "--replace-argument", position, from, to, "--apply"], 1);

        Assert.That(output, Does.Contain(failure).And.Not.Contain("🐻"));
        CheckFiles();
    }

    [TestCase("--remove", "skip", "int value", "50", "value: 50")]
    [TestCase("--reorder", "skip,value", "int skip, int value", "value: 50, skip: 25", "skip: 25, value: 50")]
    public async Task ChangeSignature_ReplacesByOriginalOrdinalWhileChangingParameters(
        string operation,
        string parameter,
        string declaration,
        string first,
        string second)
    {
        var path = Path.Combine(_directory, "Job.cs");
        File.WriteAllText(path, "class Job { int Read(int value, int skip) => value; "
            + "int Run() => Read(25, 25) + Read(skip: 25, value: 25); }");

        var output = await TestCli.Run(_directory, ["--summary", "change-signature", "Job.Read(int,int)", operation, parameter,
            "--replace-argument", "1", "25", "50", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(
            $"class Job {{ int Read({declaration}) => value; int Run() => Read({first}) + Read({second}); }}"));
        Assert.That(output, Does.Contain("updated 2 calls").And.Contain("2 literal replacements"));
        CheckFiles();
    }

    [Test]
    public async Task ChangeSignature_DoesNotReplaceAnArgumentBeingRemoved()
    {
        var path = Path.Combine(_directory, "Job.cs");
        const string original = "class Job { int Read(int x) => 1; int Run() => Read(25); }";
        File.WriteAllText(path, original);

        var output = await TestCli.Run(_directory, ["change-signature", "Job.Read(int)", "--remove", "x",
            "--replace-argument", "1", "25", "50", "--apply"], 1);

        Assert.That(output, Does.Contain("removed parameter"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
    }

    [Test]
    public async Task ChangeCalls_CanRenameWithoutChangingTheSignature()
    {
        var output = await TestCli.Run(_directory, ["--summary", "change-calls", "Store.Load(int)",
            "--argument", "1", "--replace", "25", "50", "--rename-method", "Fetch", "--apply"], 0);

        CheckFiles(Implementation.Replace("Load", "Fetch").Replace("25", "50"), Contract.Replace("Load", "Fetch"),
            Caller.Replace("Load", "Fetch").Replace("25", "50"));
        Assert.That(output, Does.Contain("renamed Store.Load(int) to Fetch (2 declarations, 3 calls) and replaced 2 arguments"));
    }

    [TestCase("--rename-method Fetch --rename-method Other")]
    [TestCase("--replace-argument 0 25 50")]
    [TestCase("--replace-argument 1 25 50 --replace-argument 1 25 40")]
    [TestCase("--replace-argument 1 25")]
    public async Task ChangeSignature_RejectsAmbiguousOrIncompleteOptions(string options)
    {
        var result = await TestCli.Run(_directory, ["--summary", "change-signature", "Store.Load(int)",
            "--add", "bool active", "--argument", "false", .. options.Split(' ').ToList(), "--apply"], 1);

        Assert.That(result, Does.Contain("Invalid refactoring").And.Not.Contain("🐻"));
        CheckFiles();
    }

    [Test]
    public async Task ChangeSignature_ExposesTheUpdatedMethodToTheNextStep()
    {
        await TestCli.Run(_directory, ["refactor", "change-signature", "Store.Load(int)",
            "--add", "bool active", "--argument", "false", "--rename-method", "Fetch",
            "--then", "change-calls", "Store.Fetch(int,bool)", "--argument", "2", "--replace", "false", "true", "--apply"], 0);

        CheckFiles("class Store : IStore { public int Fetch(int id, bool active) => id; int Run() => Fetch(25, true); }",
            "interface IStore { int Fetch(int key, bool active); }",
            "class Page { int Get(IStore s) => s.Fetch(/* first */ 25, true) + new Store().Fetch(30, true); }");
    }

    [Test]
    public async Task ChangeSignature_ProtectsExistingCallsToTheNewName()
    {
        var path = Path.Combine(_directory, "Job.cs");
        const string original = "class Base { public int Fetch(int id, bool active) => -1; } "
            + "class Job : Base { int Read(int id) => id; int Run() => Read(25) + Fetch(25, false); }";
        File.WriteAllText(path, original);

        var output = await TestCli.Run(_directory, ["change-signature", "Job.Read(int)",
            "--add", "bool active", "--argument", "false", "--rename-method", "Fetch", "--apply"], 1);

        Assert.That(output, Does.Contain("change binding"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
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
