using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.Refactor.ChangeSignature;

[TestFixture]
public class SignaturePatternCliTests
{
    private const string Contract = "interface IStore { int GetA(int id); int GetB(int id); }";
    private const string Implementation = """
        class Store : IStore
        {
            public virtual int GetA(int id) => id;
            public int GetB(int id) => GetA(id);
            public int GetB(string id) => 25;
        }
        class Special : Store
        {
            public override int GetA(int id) => base.GetA(id);
        }
        """;
    private const string Page = """
        class Page
        {
            int GetA(int id) => 0;
            int Read(IStore api, Store store) =>
                api.GetA(id: 25) + store.GetB(25) + store.GetB("25") + GetA(25) + api.GetB(1);
        }
        """;

    private string _root = string.Empty;
    private string _contract = string.Empty;
    private string _implementation = string.Empty;
    private string _page = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-signatures-").FullName;
        _contract = Path.Combine(_root, "IStore.cs");
        _implementation = Path.Combine(_root, "Store.cs");
        _page = Path.Combine(_root, "Page.cs");
        File.WriteAllText(_contract, Contract);
        File.WriteAllText(_implementation, Implementation);
        File.WriteAllText(_page, Page, Encoding.Unicode);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    private void AssertOriginal()
    {
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract));
        Assert.That(File.ReadAllText(_implementation), Is.EqualTo(Implementation));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(Page));
    }

    [TestCase("Store.Get*(int)")]
    [TestCase("IStore.Get?(int)")]
    public async Task Add_UpdatesOnlyTheSelectedSignaturesAndTheirBoundCalls(string selector)
    {
        var args = new List<string> { "--summary", "change-signature", selector, "--add", "bool trace", "--argument", "false" };
        var preview = await TestCli.Run(_root, [.. args, "--preview"], 0);
        Assert.That(preview, Does.Contain("Matched 2 members").And.Contain("declarations: 5, call sites: 5")
            .And.Contain("Scope includes IStore callers").And.Not.Contain("🐻"));
        AssertOriginal();

        var output = await TestCli.Run(_root, [.. args, "--expect", "2", "--apply"], 0);
        Assert.That(output, Does.Contain($"2 methods matching '{selector}'").And.Contain("updated 5 calls")
            .And.Contain("Verified 3 files"));
        var expected = Page.Replace("id: 25)", "id: 25, trace: false)").Replace("GetB(25)", "GetB(25, false)")
            .Replace("GetB(1)", "GetB(1, false)");
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract.Replace("int id)", "int id, bool trace)")));
        Assert.That(File.ReadAllText(_implementation), Is.EqualTo(Implementation.Replace("int id)", "int id, bool trace)")
            .Replace("GetA(id)", "GetA(id, false)")));
        Assert.That(File.ReadAllBytes(_page), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(expected))));
    }

    [Test]
    public async Task ChangeCalls_ResolvesLiteralsByParameterAndLeavesOverloadsAlone()
    {
        var result = await TestCli.Run(_root, ["--summary", "change-calls", "Store.Get*(int)", "--argument", "1",
            "--replace", "25", "80", "--expect", "2", "--apply"], 0);

        Assert.That(result, Does.Contain("updated 2 calls to 2 methods").And.Contain("Verified 1 file"));
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract));
        Assert.That(File.ReadAllText(_implementation), Is.EqualTo(Implementation));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(Page.Replace("id: 25", "id: 80").Replace("GetB(25)", "GetB(80)")));
    }

    [Test]
    public async Task CombinedRename_ReevaluatesPatternsAfterEarlierRefactorSteps()
    {
        var result = await TestCli.Run(_root, ["--summary", "refactor", "change-signature", "Store.Get*(int)",
            "--rename", "id", "key", "--replace-argument", "1", "25", "40", "--rename-method", "Read*", "--expect", "2",
            "--then", "change-calls", "Store.Read*(int)", "--argument", "1", "--replace", "40", "50", "--expect", "2",
            "--apply"], 0);

        Assert.That(result, Does.Contain("renamed 2 members").And.Contain("replaced 2 arguments").And.Contain("Verified 3 files"));
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract.Replace("Get", "Read").Replace("id", "key")));
        Assert.That(File.ReadAllText(_implementation), Is.EqualTo(Implementation.Replace("GetA(", "ReadA(").Replace("GetB(int", "ReadB(int")
            .Replace("int id)", "int key)").Replace("=> id;", "=> key;").Replace("ReadA(id)", "ReadA(key)")));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(Page.Replace("api.GetA(id: 25)", "api.ReadA(key: 50)")
            .Replace("store.GetB(25)", "store.ReadB(50)").Replace("api.GetB(1)", "api.ReadB(1)")));
    }

    [TestCase("--rename", "x", "value", "int value, int y", "int y, int value", "value: 1, y: 2", "y: 3, value: 4")]
    [TestCase("--remove", "x", null, "int y", "int y", "y: 2", "y: 3")]
    public async Task ParameterPositions_AreResolvedForEachMember(
        string option,
        string parameter,
        string? newName,
        string first,
        string second,
        string callA,
        string callB)
    {
        const string template = "class Api { int LoadA(int x, int y) => y; int LoadB(int y, int x) => y; " +
            "int Run() => LoadA(x: 1, y: 2) + LoadB(y: 3, x: 4); }";
        var path = Path.Combine(_root, "Api.cs");
        File.WriteAllText(path, template);
        var args = new List<string> { "change-signature", "Api.Load*(int,int)", option, parameter };
        if (newName != null)
        {
            args.Add(newName);
        }

        await TestCli.Run(_root, [.. args, "--expect", "2", "--apply"], 0);
        var expected = $"class Api {{ int LoadA({first}) => y; int LoadB({second}) => y; " +
            $"int Run() => LoadA({callA}) + LoadB({callB}); }}";
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
        AssertOriginal();
    }

    [TestCase("0", "--preview")]
    [TestCase("x", "--apply")]
    [TestCase("3", "--apply")]
    [TestCase("1", "--preview")]
    [TestCase(null, "--apply")]
    public async Task WrongCounts_AbortBeforeAnyEarlierStepWrites(string? count, string mode)
    {
        var args = new List<string> { "--summary", "refactor", "edit", "Page.cs", "--replace", "=> 0;", "=> 42;",
            "--then", "change-signature", "Store.Get*(int)", "--add", "bool log", "--argument", "true" };
        if (count != null)
        {
            args.AddRange(["--expect", count]);
        }

        var error = await TestCli.Run(_root, [.. args, mode], 1);
        Assert.That(error, Does.Not.Contain("🐻").And.Not.Contain("Would change"));
        AssertOriginal();
    }

    [Test]
    public async Task Reordering_NestedCallsKeepsArgumentEvaluationOrder()
    {
        const string source = """
            class Price
            {
                int RateA(int units, int cents) => units * cents;
                int RateB(int units, int cents) => units + cents;
                int Next() => 3;
                int Total() => RateA(Next(), RateB(Next(), Next()));
            }
            """;
        var path = Path.Combine(_root, "Price.cs");
        File.WriteAllText(path, source);
        var output = await TestCli.Run(_root, ["--summary", "change-signature", "Price.Rate?(int,int)",
            "--reorder", "cents,units", "--expect", "2", "--apply"], 0);

        Assert.That(output, Does.Contain("updated 2 calls").And.Contain("Verified 1 file"));
        var expected = source.Replace("int units, int cents", "int cents, int units")
            .Replace("RateA(Next(), RateB(Next(), Next()))", "RateA(units: Next(), cents: RateB(units: Next(), cents: Next()))");
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
        AssertOriginal();
    }

    [Test]
    public async Task RemovingArguments_RejectsASideEffectOnTheLastMember()
    {
        const string source = """
            class Price
            {
                int RateA(int units, int cents) => units;
                int RateB(int units, int cents) => units;
                int Next() => 3;
                int Total() => RateA(1, 2) + RateB(3, Next());
            }
            """;
        var path = Path.Combine(_root, "Price.cs");
        File.WriteAllText(path, source);
        var error = await TestCli.Run(_root, ["--summary", "change-signature", "Price.Rate*(int,int)",
            "--remove", "cents", "--expect", "2", "--apply"], 1);

        Assert.That(error, Does.Contain("RateB").And.Contain("side effects").And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        AssertOriginal();
    }

    [TestCase("change-signature", "Store.Get*(int)", "--add", "bool log", "--argument", "true", "--rename-method", "Read", "--expect", "2")]
    [TestCase("change-signature", "Store.Get?(int)", "--add", "bool log", "--argument", "true", "--rename-method", "Read*", "--expect", "2")]
    [TestCase("change-signature", "Store.Get*(int)", "--group", "id", "Options value")]
    [TestCase("change-signature", "Store.Get*(int)", "--thread", "token", "--from", "25")]
    [TestCase("change-calls", "Get*(int)", "--argument", "1", "--replace", "25", "20", "--expect", "2")]
    [TestCase("change-calls", "Store.Get*", "--argument", "1", "--replace", "25", "20", "--expect", "2")]
    [TestCase("change-calls", "Store.GetA(int)", "--argument", "1", "--replace", "25", "20", "--expect", "1")]
    [TestCase("change-calls", "Store.Missing*(int)", "--argument", "1", "--replace", "25", "20", "--expect", "2")]
    public async Task InvalidPatterns_DoNotApplyPartialRequests(params string[] args)
    {
        var error = await TestCli.Run(_root, ["--summary", .. args, "--apply"], 1);
        Assert.That(error, Is.Not.Empty.And.Not.Contain("🐻").And.Not.Contain("Unhandled exception"));
        AssertOriginal();
    }

    [Test]
    public async Task LiteralReplacement_RequiresAMatchForEveryMethod()
    {
        var error = await TestCli.Run(_root, ["--summary", "change-calls", "Store.Get*(int)", "--argument", "1",
            "--replace", "1", "42", "--expect", "2", "--apply"], 1);

        Assert.That(error, Does.Contain("GetA").And.Contain("No call sites matched").And.Not.Contain("🐻"));
        AssertOriginal();
    }

    [TestCase("int GetB(int id, bool trace) => 0;", "compiler error")]
    [TestCase("System.Func<int, int> Use() => GetB;", "method group")]
    [TestCase("int Use(dynamic obj) => obj.GetB(1);", "unresolved")]
    [TestCase("#if DEBUG\nint Use() => GetB(1);\n#endif", "conditional compilation")]
    public async Task UnsafeMember_StopsTheWholeOperation(string member, string reason)
    {
        var source = Implementation.Replace("public int GetB(string", member + "\n    public int GetB(string");
        File.WriteAllText(_implementation, source);
        var error = await TestCli.Run(_root, ["--summary", "change-signature", "Store.Get*(int)", "--add", "bool trace",
            "--argument", "true", "--expect", "2", "--apply"], 1);

        Assert.That(error, Does.Contain(reason).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract));
        Assert.That(File.ReadAllText(_implementation), Is.EqualTo(source));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(Page));
    }
}
