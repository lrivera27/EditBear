using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class MethodBatchCliTests
{
    private const string CSharp = """
        class Page
        {
            // ReadA 25
            int ReadA(int id) => id + 25;
            int ReadA(string id) => 25;
            int ReadB(int id) { var text = "25"; return 25 + 125; }
            int Write(int id) => 25;
        }
        class Other { int ReadA(int id) => 25; }
        """;

    private const string VisualBasic = """
        Class Page
            Function [ReadA](id As Integer) As Integer
                Return id + 25
            End Function
            Function ReadA(id As String) As Integer
                Return 25
            End Function
            Function ReadB(
                id As Integer) As Integer
                Dim text = "25" ' 25
                Return 25 + 125
            End Function
            Function Write(id As Integer) As Integer
                Return 25
            End Function
        End Class
        """;

    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-methods-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("Page.cs", "Page.Read?(int)", "Page.ReadA(int)", "Page.ReadB(int)")]
    [TestCase("Page.vb", "page.reaD*(integer)", "Page.ReadA(Integer)", "ReadB")]
    public async Task PatternAndNamedEdits_ChangeOnlyTheSelectedBodies(
        string file,
        string pattern,
        string first,
        string second)
    {
        var path = Path.Combine(_root, file);
        var source = (file == "Page.cs" ? CSharp : VisualBasic).ReplaceLineEndings("\r\n");
        var expected = source.Replace("id + 25", "id + 1000").Replace("25 + 125", "1000 + 125");
        File.WriteAllText(path, source, Encoding.Unicode);
        var original = File.ReadAllBytes(path);

        var preview = await TestCli.Run(_root, ["edit", "--details", file, "--in=2", pattern, "--replace", "25", "1000", "--preview"], 0);
        Assert.That(preview, Does.Contain("matched 2 methods").And.Contain("ReadA:").And.Contain("ReadB:").And.Not.Contain("Write:"));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));

        var output = await TestCli.Run(_root, ["--summary", "edit", file, "--in=2", pattern, "--replace", "25", "1000", "--apply"], 0);
        Assert.That(output, Does.Contain("made 2 replacements").And.Contain("Verified 1 file"));
        var revised = File.ReadAllBytes(path);
        Assert.That(revised, Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(expected))));

        File.WriteAllBytes(path, original);
        await TestCli.Run(_root, ["edit", file, "--in", second, "--replace", "25", "1000",
            "--in", first, "--replace", "25", "1000", "--apply"], 0);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(revised));
    }

    [Test]
    public async Task Pattern_CountsEachFileAndEachMethodIndependently()
    {
        var first = Path.Combine(_root, "A.cs");
        var second = Path.Combine(_root, "B.vb");
        File.WriteAllText(first, "class A { int Get() => 25 + 25; int GetMore() => 25 + 25; }");
        File.WriteAllText(second, "Class B\nFunction GetOne() As Integer\nReturn 25\nEnd Function\nEnd Class");

        var output = await TestCli.Run(_root,
            ["--summary", "edit", "A.cs", "B.vb", "--in", "Get*", "--replace=2,1", "25", "3", "--apply"], 0);

        Assert.That(output, Does.Contain("made 5 replacements").And.Contain("Verified 2 files"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("class A { int Get() => 3 + 3; int GetMore() => 3 + 3; }"));
        Assert.That(File.ReadAllText(second), Does.Contain("Return 3"));
    }

    [TestCase("--in", "Missing*", "No methods matched")]
    [TestCase("--in=2", "Read*", "but found 4")]
    [TestCase("--in=0", "Read*", "positive method count")]
    [TestCase("--in=x", "Read*", "positive method count")]
    [TestCase("--in=2", "Write", "pattern")]
    [TestCase("--in", "read*", "No methods matched")]
    public async Task WrongScope_DoesNotTouchAnEarlierGroup(string option, string selector, string reason)
    {
        var path = Path.Combine(_root, "Page.cs");
        File.WriteAllText(path, CSharp);
        var output = await TestCli.Run(_root, ["--summary", "edit", "Page.cs", "--in", "Write", "--replace", "25", "9",
            "--next", "Page.cs", option, selector, "--replace", "25", "80", "--apply"], 1);

        Assert.That(output, Does.Contain(reason).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(CSharp));
    }

    [TestCase("125", "no code match")]
    [TestCase("25 + 25", "matched more than once")]
    [TestCase("26", "no exact match")]
    public async Task Pattern_RequiresAnExactCountInEveryBody(string expression, string reason)
    {
        var path = Path.Combine(_root, "Page.cs");
        var source = $"class Page {{ int ReadA() => 25; int ReadB() => {expression}; }}";
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_root, ["edit", "Page.cs", "--in", "Read*", "--replace", "25", "50", "--apply"], 1);

        Assert.That(output, Does.Contain("ReadB:1").And.Contain(reason));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("25; } int Escape() { return 3", "method boundary")]
    [TestCase("25 +", "syntax error")]
    [TestCase("25;\n#pragma warning disable\nreturn 3", "directives")]
    public async Task Pattern_VerifiesTheRewrittenFileBeforeWriting(string replacement, string reason)
    {
        const string source = "class A { int Read1() { return 25; } int Read2() { return 25; } }";
        var path = Path.Combine(_root, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_root, ["edit", "A.cs", "--in", "Read*", "--replace", "25", replacement, "--apply"], 1);

        Assert.That(output, Does.Contain(reason));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Pattern_RefusesConditionalCodeAndCompilerErrors()
    {
        var path = Path.Combine(_root, "Page.cs");
        var conditional = "#if true\n" + CSharp + "\n#endif\n";
        File.WriteAllText(path, conditional);
        var output = await TestCli.Run(_root, ["edit", "Page.cs", "--in", "Read*", "--replace", "25", "3", "--apply"], 1);
        Assert.That(output, Does.Contain("directives"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(conditional));

        File.WriteAllText(path, CSharp);
        output = await TestCli.Run(_root, ["edit", "--check", "Page.cs", "--in", "Read*", "--replace", "25", "missing", "--apply"], 1);
        Assert.That(output, Does.Contain("compiler error").And.Contain("missing"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(CSharp));
    }

    [TestCase("--replace-comment", "Read*", "method pattern")]
    [TestCase("--rename", "Read*", "method pattern")]
    [TestCase("--replace", "ReadA", "ambiguous")]
    public async Task UncertainOrUnsupportedScopes_DoNotExpand(string operation, string selector, string reason)
    {
        var path = Path.Combine(_root, "Page.cs");
        File.WriteAllText(path, CSharp);
        var output = await TestCli.Run(_root, ["edit", "Page.cs", "--in", selector, operation, "25", "80",
            "--in", "Write", "--replace", "25", "80", "--apply"], 1);

        Assert.That(output, Does.Contain(reason));
        Assert.That(File.ReadAllText(path), Is.EqualTo(CSharp));
    }

    [Test]
    public async Task ParameterPunctuation_StillSelectsOneExactOverload()
    {
        const string source = "unsafe class A { int Read(int* p) => 3; int Read(int? p) => 3; int Read(int p) => 3; }";
        var path = Path.Combine(_root, "A.cs");
        File.WriteAllText(path, source);

        await TestCli.Run(_root, ["edit", "A.cs", "--in", "Read(int*)", "--replace", "3", "11",
            "--in", "Read(int?)", "--replace", "3", "29", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo("unsafe class A { int Read(int* p) => 11; int Read(int? p) => 29; int Read(int p) => 3; }"));
    }

    [Test]
    public async Task Pattern_PreservesDirectivesAndReevaluatesConsecutiveReplacements()
    {
        const string source = "#nullable enable\nclass A {\n#region Clients\nint Get() => 4;\nint GetMore() => 4;\n#endregion\n}";
        var path = Path.Combine(_root, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_root, ["--summary", "edit", "A.cs", "--in=2", "Get*", "--replace", "4", "104",
            "--replace", "104", "3", "--apply"], 0);

        Assert.That(output, Does.Contain("made 4 replacements").And.Contain("Verified 1 file"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("=> 4", "=> 3")));
    }

    [Test]
    public async Task Pattern_KeepsVisualBasicTerminatorsInPlace()
    {
        var path = Path.Combine(_root, "Page.vb");
        File.WriteAllText(path, VisualBasic);
        const string escape = "25\nEnd Function\nFunction Escape() As Integer\nReturn 3";

        var error = await TestCli.Run(_root, ["edit", "Page.vb", "--in", "read*", "--replace", "25", escape, "--apply"], 1);

        Assert.That(error, Does.Contain("method boundary"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(VisualBasic));
    }

    [Test]
    public async Task Pattern_ReportsEveryFileSeparatelyWithoutSharingResolvedCounts()
    {
        var paths = new List<string>();
        for (var index = 1; index <= 8; index++)
        {
            var name = $"Page{index}.cs";
            paths.Add(name);
            var methods = Enumerable.Range(1, index).Select(n => $"int Read{n}() => 25;");
            File.WriteAllText(Path.Combine(_root, name), $"class Page{index} {{ {string.Join(" ", methods)} }}");
        }

        var preview = await TestCli.Run(_root, ["edit", .. paths, "--in", "Read*", "--replace", "25", "30", "--preview"], 0);
        Assert.That(preview, Does.Contain("Page1.cs matched 1 method").And.Contain("Page8.cs matched 8 methods"));
        var output = await TestCli.Run(_root, ["--summary", "edit", .. paths, "--in", "Read*", "--replace", "25", "30", "--apply"], 0);
        Assert.That(output, Does.Contain("made 36 replacements").And.Contain("Verified 8 files"));
        foreach (var path in paths)
        {
            Assert.That(File.ReadAllText(Path.Combine(_root, path)), Does.Not.Contain("=> 25;"));
        }
    }

    [TestCase(true, "Invalid C# edit", "no exact match")]
    [TestCase(false, "no exact match", "Invalid C# edit")]
    public async Task CheckedFiles_KeepArgumentOrderForSyntaxAndPlanningFailures(bool syntaxFirst, string first, string other)
    {
        var path = Path.Combine(_root, "Page.cs");
        var second = Path.Combine(_root, "Other.cs");
        File.WriteAllText(path, CSharp);
        File.WriteAllText(second, "class C { int Read() => 12; }");
        var syntax = new List<string> { "Page.cs", "--replace", "class Page", "class {" };
        var missing = new List<string> { "Other.cs", "--replace", "missing", "4" };
        var args = new List<string> { "--summary", "edit", "--check" };
        args.AddRange(syntaxFirst ? syntax : missing);
        args.Add("--next");
        args.AddRange(syntaxFirst ? missing : syntax);
        args.Add("--apply");

        var output = await TestCli.Run(_root, args, 1);

        Assert.That(output, Does.Contain(first).And.Not.Contain(other).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(CSharp));
        Assert.That(File.ReadAllText(second), Is.EqualTo("class C { int Read() => 12; }"));
    }

    [Test]
    public async Task CheckedFiles_VerifyCombinedChangesAndRespectLaterSemanticEdits()
    {
        var path = Path.Combine(_root, "A.cs");
        var client = Path.Combine(_root, "B.cs");
        File.WriteAllText(path, "class A { public static int Get() => 25; }");
        File.WriteAllText(client, "class B { int Run() { var sum = A.Get(); return sum; } }");

        var output = await TestCli.Run(_root, ["--summary", "refactor", "edit", "B.cs", "--replace", "A.Get()", "A.Fetch()",
            "--next", "A.cs", "--replace", "Get()", "Fetch()", "--in=1", "Fetch*", "--replace", "25", "40",
            "--then", "edit", "B.cs", "--in", "Run", "--rename", "sum", "total", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 2 files"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("class A { public static int Fetch() => 40; }"));
        Assert.That(File.ReadAllText(client), Is.EqualTo("class B { int Run() { var total = A.Fetch(); return total; } }"));
    }

    [TestCase("Large.cs", 5)]
    [TestCase("Large.vb", 13)]
    public async Task LateFailure_ReportsTheFirstBadSelectorInCommandOrder(string file, int firstError)
    {
        var path = Path.Combine(_root, file);
        var methods = Enumerable.Range(1, 17).Reverse();
        var source = file == "Large.cs"
            ? "class A {\n" + string.Concat(methods.Select(i => $"int M{i}() => 1;\n")) + "}"
            : "Class A\n" + string.Concat(methods.Select(i => $"Function M{i}() As Integer\nReturn 1\nEnd Function\n")) + "End Class";
        File.WriteAllText(path, source);
        var args = new List<string> { "edit", file };
        for (var index = 1; index <= 17; index++)
        {
            var find = index == firstError || index == 17 ? "99" : "1";
            args.AddRange(["--in", $"M{index}", "--replace", find, "1000"]);
        }

        var error = await TestCli.Run(_root, [.. args, "--apply"], 1);

        Assert.That(error, Does.Contain($"Change {firstError} found no exact match").And.Not.Contain("Change 17"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task ScopedGroups_SeeEarlierChangesAndReportTheFirstFailedRequest()
    {
        var path = Path.Combine(_root, "Page.cs");
        File.WriteAllText(path, CSharp);
        var failure = await TestCli.Run(_root, ["edit", "Page.cs", "--in", "Write", "--replace", "81", "2",
            "--in", "ReadA", "--replace", "25", "3", "--apply"], 1);
        Assert.That(failure, Does.Contain("Change 1").And.Contain("no exact match").And.Not.Contain("ambiguous"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(CSharp));

        var output = await TestCli.Run(_root, ["--summary", "refactor", "edit", "Page.cs",
            "--in", "Read*", "--replace", "25", "51", "--then", "edit", "Page.cs",
            "--in", "ReadB", "--replace", "51", "1", "--in", "Write", "--replace", "25", "125",
            "--in", "Write", "--replace", "125", "5", "--apply"], 0);
        Assert.That(output, Does.Contain("made 4 replacements").And.Contain("made 3 replacements").And.Contain("Verified 1 file"));
        Assert.That(File.ReadAllText(path), Does.Contain("return 1 + 125").And.Contain("Write(int id) => 5").And.Contain("id + 51"));
    }
}
