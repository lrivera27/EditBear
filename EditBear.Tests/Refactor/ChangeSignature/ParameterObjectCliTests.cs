using NUnit.Framework;

namespace EditBear.Tests.Refactor.ChangeSignature;

[TestFixture]
public class ParameterObjectCliTests
{
    private const string Method = "public static int Run(int id, bool log, int count = 4, string? title = null) => log ? count : id;";
    private const string Source = "namespace App; internal static class Store { " + Method + " }";
    private const string Caller = "namespace UI; class Page { int Read() => App.Store.Run(1, title: Next(), log: true); string Next() => \"T\"; }";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-options-").FullName;
        Directory.CreateDirectory(Path.Combine(_root, "Logic"));
        Write("Logic/Store.cs", Source);
        Write("Page.cs", Caller);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview", false, "log")]
    [TestCase("--apply", true, "log")]
    [TestCase("--apply", true, "2")]
    public async Task Group_MigratesNamedAndPositionalCallsInEvaluationOrder(
        string mode,
        bool apply,
        string first)
    {
        var source = Source.Replace(Method, Method + " static int Another() => Run(1, false, 3);");
        Write("Logic/Store.cs", source);
        var result = await TestCli.Run(_root, ["--summary", "change-signature", "Store.Run", "--group", first, "RunOptions options", mode], 0);

        Assert.That(result, Does.Contain("RunOptions"));
        if (!apply)
        {
            Assert.That(result, Does.Not.Contain("Verified"));
            AssertOriginals(source);
            return;
        }

        Assert.That(result, Does.Contain("2 calls").And.Contain("Verified 3 files"));
        var options = Read("Logic/RunOptions.cs");
        Assert.That(options, Does.Contain("namespace App;").And.Contain("internal class RunOptions"));
        Assert.That(options, Does.Contain("public bool Log { get; set; }"));
        Assert.That(options, Does.Contain("public int Count { get; set; } = 4;"));
        Assert.That(options, Does.Contain("public string? Title { get; set; }"));
        Assert.That(Read("Logic/Store.cs"), Does.Contain("Run(int id, RunOptions options) => options.Log ? options.Count : id;")
            .And.Contain("Log = false, Count = 3"));
        Assert.That(Read("Page.cs"), Does.Contain("Title = Next(), Log = true"));
    }

    [Test]
    public async Task Group_MigratesOmittedDefaultsAndAllowsAnotherStep()
    {
        var method = "public static int Run(int id, int size = 10, bool log = true) => log ? id : size;";
        Write("Logic/Store.cs", Source.Replace(Method, method));
        Write("Page.cs", "class Page { int Load() => App.Store.Run(2); }");

        await TestCli.Run(_root, ["refactor", "change-signature", "Store.Run(int,int,bool)", "--group", "2", "Settings config",
            "--then", "edit", "Logic/Store.cs", "--in", "Run", "--replace", "config.Size", "config.Size + 1", "--apply"], 0);

        Assert.That(Read("Page.cs"), Does.Contain("Run(2, new ").And.Contain("Settings()"));
        Assert.That(Read("Logic/Store.cs"), Does.Contain("config.Size + 1"));
        Assert.That(Read("Logic/Settings.cs"), Does.Contain("public bool Log { get; set; } = true;"));
    }

    [TestCase("int a, bool b", "nameof(a).Length")]
    [TestCase("int a, bool b", "a++")]
    [TestCase("int a, int A", "a + A")]
    [TestCase("int a, int b", "new { a, b }.a")]
    [TestCase("int a, /* keep */ int b", "a + b")]
    [TestCase("int a, int b", "a + b + options")]
    [TestCase("ref int a, int b", "a + b")]
    [TestCase("int a, int b", "(a = b)")]
    public async Task Group_StopsOnUnsafeParameterOrUse(string parameters, string expression)
    {
        var source = $"class Store {{ int options = 1; int Run({parameters}) => {expression}; }}";
        Write("Logic/Store.cs", source);
        Write("Page.cs", string.Empty);

        await TestCli.Run(_root, ["change-signature", "Store.Run", "--group", "1", "RunOptions options", "--apply"], 1);

        Assert.That(Read("Logic/Store.cs"), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_root, "Logic/RunOptions.cs")), Is.False);
    }

    [TestCase("missing", "RunOptions options")]
    [TestCase("0", "RunOptions options")]
    [TestCase("4", "RunOptions options")]
    [TestCase("2", "../Options options")]
    [TestCase("2", "RunOptions class")]
    [TestCase("2", "RunOptions id")]
    public async Task Group_RejectsInvalidGroup(string first, string declaration)
    {
        await TestCli.Run(_root, ["change-signature", "Store.Run", "--group", first, declaration, "--apply"], 1);

        AssertOriginals(Source);
    }

    [Test]
    public async Task Group_LeavesExistingSiblingUntouched()
    {
        Write("Logic/RunOptions.cs", "// keep");

        await TestCli.Run(_root, ["change-signature", "Store.Run", "--group", "2", "RunOptions options", "--apply"], 1);

        Assert.That(Read("Logic/RunOptions.cs"), Is.EqualTo("// keep"));
        Assert.That(Read("Logic/Store.cs"), Is.EqualTo(Source));
        Assert.That(Read("Page.cs"), Is.EqualTo(Caller));
    }

    [TestCase("int Read() => App.Store.Run(log: true, id: 1);")]
    [TestCase("System.Func<int, bool, int, string?, int> Read() => App.Store.Run;")]
    public async Task Group_RejectsInterleavedArgumentsAndMethodGroups(string member)
    {
        var caller = "class Page { " + member + " }";
        Write("Page.cs", caller);

        await TestCli.Run(_root, ["change-signature", "Store.Run", "--group", "2", "RunOptions options", "--apply"], 1);

        Assert.That(Read("Logic/Store.cs"), Is.EqualTo(Source));
        Assert.That(Read("Page.cs"), Is.EqualTo(caller));
        Assert.That(File.Exists(Path.Combine(_root, "Logic/RunOptions.cs")), Is.False);
    }

    private void AssertOriginals(string source)
    {
        Assert.That(Read("Logic/Store.cs"), Is.EqualTo(source));
        Assert.That(Read("Page.cs"), Is.EqualTo(Caller));
        Assert.That(File.Exists(Path.Combine(_root, "Logic/RunOptions.cs")), Is.False);
    }

    private void Write(string path, string source)
    {
        File.WriteAllText(Path.Combine(_root, path), source);
    }

    private string Read(string path)
    {
        return File.ReadAllText(Path.Combine(_root, path));
    }
}
