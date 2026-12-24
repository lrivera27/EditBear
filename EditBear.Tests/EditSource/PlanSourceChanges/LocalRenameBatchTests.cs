using NUnit.Framework;

namespace EditBear.Tests.EditSource.PlanSourceChanges;

[TestFixture]
public class LocalRenameBatchTests
{
    private const string Source = """
        using System;
        class Store
        {
            int size = 4;
            int GetA(int n)
            {
                var size = n + this.size;
                Func<int> read = () => size;
                return read() + size; // size
            }
            int GetA() => size;
            int GetB(int n) { var size = n; return size; }
            int Put(int n) { var size = n; return size; }
        }
        class Other { int GetA(int n) { var size = n; return size; } }
        """;

    private const string Expected = """
        using System;
        class Store
        {
            int size = 4;
            int GetA(int n)
            {
                var limit = n + this.size;
                Func<int> read = () => limit;
                return read() + limit; // size
            }
            int GetA() => size;
            int GetB(int n) { var limit = n; return limit; }
            int Put(int n) { var size = n; return size; }
        }
        class Other { int GetA(int n) { var size = n; return size; } }
        """;

    private string _root = string.Empty;
    private string _file = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-locals-").FullName;
        _file = Path.Combine(_root, "Store.cs");
        File.WriteAllText(_file, Source);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("Store.Get*(int)")]
    [TestCase("Store.Get?(int)")]
    public async Task Pattern_PreviewsMethodsAndRenamesOnlyBoundLocals(string pattern)
    {
        var preview = await TestCli.Run(_root, ["--summary", "edit", "--details", "Store.cs", "--in", pattern,
            "--rename", "size", "limit", "--preview"], 0);
        Assert.That(preview, Does.Contain("matched 2 methods").And.Contain("GetA:5 GetB:12").And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Source));

        var output = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", "--in=2", pattern,
            "--rename", "size", "limit", "--apply"], 0);
        Assert.That(output, Does.Contain("Changed Store.cs").And.Contain("renamed 2 locals. Verified 1 file"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Expected));
    }

    [Test]
    public async Task ExactMethods_CanRunOutOfSourceOrderAndChangeAgain()
    {
        var output = await TestCli.Run(_root, ["--summary", "edit", "Store.cs",
            "--in", "GetB", "--rename", "size", "cap",
            "--in", "Store.GetA(int)", "--rename", "size", "limit",
            "--in", "GetB", "--rename", "cap", "limit", "--apply"], 0);

        Assert.That(output, Does.Contain("renamed 3 locals. Verified 1 file"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Expected));
    }

    [Test]
    public async Task Pattern_ResolvesAgainstPreviousEditsAndExposesNewNamesToLaterSteps()
    {
        var output = await TestCli.Run(_root, ["--summary", "refactor", "edit", "Store.cs",
            "--replace", "GetB(", "GetC(", "--in=2", "Store.Get*(int)", "--rename", "size", "limit",
            "--then", "edit", "Store.cs", "--in", "GetC", "--rename", "limit", "cap", "--apply"], 0);

        Assert.That(output, Does.Contain("renamed 2 locals").And.Contain("Verified 1 file"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Expected.Replace("GetB(int n) { var limit = n; return limit;",
            "GetC(int n) { var cap = n; return cap;")));
    }

    [TestCase("--in", "Store.Get*(int)", "method pattern")]
    [TestCase("--in=1", "Store.Get*(int)", "but found 2")]
    [TestCase("--in=3", "Store.Get*", "GetA")]
    [TestCase("--in=1", "Missing*", "No methods")]
    public async Task Pattern_RefusesUncheckedCountsOrMissingLocals(string option, string pattern, string reason)
    {
        var output = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", option, pattern,
            "--rename", "size", "limit", "--apply"], 1);

        Assert.That(output, Does.Contain(reason).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Source));
    }

    [TestCase("var limit = 1; return size + limit;", "unused")]
    [TestCase("return nameof(size).Length;", "nameof")]
    [TestCase("return new { size }.size;", "inferred")]
    [TestCase("return missing;", "compiler errors")]
    public async Task Pattern_RejectsAnUnsafeMethodBeforeWritingEitherFile(string body, string reason)
    {
        var other = Path.Combine(_root, "More.cs");
        var source = $"class More {{ int GetC(int n) {{ var size = n; {body} }} }}";
        File.WriteAllText(other, source);

        var output = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", "--in=2", "Store.Get*(int)",
            "--rename", "size", "limit", "--next", "More.cs", "--in=1", "Get*", "--rename", "size", "limit",
            "--apply"], 1);

        Assert.That(output, Does.Contain("More.cs").And.Contain("GetC").And.Contain(reason).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Source));
        Assert.That(File.ReadAllText(other), Is.EqualTo(source));
    }

    [Test]
    public async Task ExactMethods_ReportTheFirstFailureInRequestOrder()
    {
        var error = await TestCli.Run(_root, ["edit", "Store.cs",
            "--in", "Put", "--rename", "size", "count",
            "--in", "GetB", "--rename", "absent", "limit",
            "--in", "GetA", "--rename", "size", "limit", "--apply"], 1);

        Assert.That(error, Does.Contain("Change 2 --rename in 'GetB'").And.Contain("absent"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Source));
    }

    [Test]
    public async Task IndependentFiles_CheckEachCountAndUpdateEachFileOnlyOnce()
    {
        var other = Path.Combine(_root, "Cache.cs");
        const string source = "class Cache { int GetX() { int size = 4; return size; } }";
        File.WriteAllText(other, source);

        var output = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", "--in=2", "Store.Get*(int)",
            "--rename", "size", "limit", "--next", "Cache.cs", "--in=1", "Get*", "--rename", "size", "items",
            "--apply"], 0);

        Assert.That(output, Does.Contain("renamed 3 locals. Verified 2 files"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Expected));
        Assert.That(File.ReadAllText(other), Is.EqualTo(source.Replace("size", "items")));
    }

    [TestCase("Store.cs", "Cache.cs", "GetA")]
    [TestCase("Cache.cs", "Store.cs", "GetX")]
    public async Task FileOrder_DeterminesTheFirstError(string first, string second, string method)
    {
        var other = Path.Combine(_root, "Cache.cs");
        const string source = "class Cache { int GetX(int n) { return n; } }";
        File.WriteAllText(other, source);

        var output = await TestCli.Run(_root, ["edit", first, second, "--in", "Get*(int)", "--rename",
            "missing", "value", "--preview"], 1);

        Assert.That(output, Does.Contain(first).And.Contain(method).And.Not.Contain(second));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Source));
        Assert.That(File.ReadAllText(other), Is.EqualTo(source));
    }

    [Test]
    public async Task Pattern_RejectsVisualBasicWithoutTreatingTheRenameAsText()
    {
        const string source = "Class C\nFunction GetA() As Integer\nDim size = 4\nReturn size\nEnd Function\nEnd Class";
        var file = Path.Combine(_root, "Store.vb");
        File.WriteAllText(file, source);
        var output = await TestCli.Run(_root, ["edit", "Store.vb", "--in=1", "Get*", "--rename", "size", "limit", "--apply"], 1);

        Assert.That(output, Does.Contain("C#"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [TestCase("\n", false)]
    [TestCase("\r\n", true)]
    public async Task LargeRename_PreservesQualifiedFieldsCapturesAndEncoding(string newline, bool unicode)
    {
        const int count = 320;
        var encoding = unicode ? System.Text.Encoding.Unicode : new System.Text.UTF8Encoding(false);
        var source = Methods(count, "size").ReplaceLineEndings(newline);
        var expected = Methods(count, "limit").ReplaceLineEndings(newline);
        File.WriteAllText(_file, source, encoding);

        var result = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", $"--in={count}", "Get*",
            "--rename", "size", "limit", "--apply"], 0);

        Assert.That(result, Does.Contain($"renamed {count} locals. Verified 1 file"));
        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(encoding.GetPreamble().Concat(encoding.GetBytes(expected))));
    }

    [Test]
    public async Task LargeRename_ExposesNewNamesToTheNextEditAndRejectsItsCompilerError()
    {
        const int count = 320;
        var source = Methods(count, "size");
        File.WriteAllText(_file, source);

        var result = await TestCli.Run(_root, ["--summary", "refactor", "edit", "Store.cs", $"--in={count}", "Get*",
            "--rename", "size", "limit", "--then", "edit", "Store.cs", "--in", "Get319",
            "--replace", "=> limit;", "=> missing;", "--apply"], 1);

        Assert.That(result, Does.Contain("Store.cs").And.Contain("CS0103").And.Contain("missing").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(source));
    }

    private static string Methods(int count, string local)
    {
        var methods = Enumerable.Range(0, count).Select(index => $$"""
                int Get{{index}}(int n)
                {
                    var {{local}} = n + this.size;
                    System.Func<int> read = () => {{local}};
                    return read() + {{index}};
                }
            """);
        return "class Store\n{\n    private int size = 3; // café\n" + string.Join("\n", methods) + "\n}\n";
    }
}
