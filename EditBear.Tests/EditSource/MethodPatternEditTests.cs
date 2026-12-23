using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class MethodPatternEditTests
{
    private const string CSharp = """
        class Store
        {
            /// <summary>Old</summary>
            string GetFirst(int id)
            {
                // Old Run();
                Run();
                return "Old";
            }
            /// <summary>Old</summary>
            string GetNext(int id)
            {
                // Old Run();
                Run();
                return "Old";
            }
            /// <summary>Old</summary>
            void GetNext() { Run(); }
            void Run() { }
        }
        """;

    private const string Basic = """
        Class Store
            ''' <summary>Old</summary>
            Function GetFirst(id As Integer) As String
                ' Old Run()
                Run()
                Return "Old"
            End Function
            ''' <summary>Old</summary>
            Function GetNext(id As Integer) As String
                ' Old Run()
                Run()
                Return "Old"
            End Function
            ''' <summary>Old</summary>
            Sub GetNext()
                Run()
            End Sub
            Sub Run()
            End Sub
        End Class
        """;

    private string _root = string.Empty;
    private string _cs = string.Empty;
    private string _vb = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-method-pattern-").FullName;
        _cs = Path.Combine(_root, "Store.cs");
        _vb = Path.Combine(_root, "Store.vb");
        File.WriteAllText(_cs, CSharp);
        File.WriteAllText(_vb, Basic, Encoding.Unicode);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Comments_PreserveCodeOverloadsAndEncoding(bool pattern)
    {
        var arguments = new List<string> { "--summary", "edit", "Store.cs" };
        arguments.AddRange(Comments(pattern, "Store.Get", "(int)"));
        arguments.AddRange(["--next", "Store.vb"]);
        arguments.AddRange(Comments(pattern, "store.get", "(Integer)"));

        var preview = await TestCli.Run(_root, [.. arguments, "--preview"], 0);
        Assert.That(preview, Does.Contain("Would change Store.cs").And.Contain("Would change Store.vb"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(CSharp));
        Assert.That(File.ReadAllText(_vb), Is.EqualTo(Basic));

        var result = await TestCli.Run(_root, [.. arguments, "--apply"], 0);
        Assert.That(result, Does.Contain("8 comment replacements. Verified 2 files"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(UpdateComments(CSharp)));
        var expected = Encoding.Unicode.GetBytes(UpdateComments(Basic));
        Assert.That(File.ReadAllBytes(_vb), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(expected)));
    }

    private static List<string> Comments(bool pattern, string prefix, string signature)
    {
        var edit = new List<string> { "--replace-comment=2", "Old", "Current" };
        return pattern
            ? ["--in=2", prefix + "*" + signature, .. edit]
            : ["--in", prefix + "Next" + signature, .. edit, "--in", prefix + "First" + signature, .. edit];
    }

    private static string UpdateComments(string source)
    {
        var last = source.LastIndexOf("<summary>", StringComparison.Ordinal);
        return source[..last].Replace(">Old<", ">Current<").Replace("Old Run", "Current Run") + source[last..];
    }

    [TestCase("I.cs", "interface I {\n/// <summary>old</summary>\nvoid RunA();\n/// <summary>old</summary>\nvoid RunB();\n}")]
    [TestCase("I.vb", "Interface I\n''' <summary>old</summary>\nSub RunA()\n''' <summary>old</summary>\nSub RunB()\nEnd Interface")]
    public async Task Comments_IncludeDeclarationsWithoutBodies(string name, string source)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, source);
        await TestCli.Run(_root, ["edit", name, "--in=2", "I.Run?", "--replace-comment", "old", "new", "--apply"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("old", "new")));
    }

    [TestCase("Store.cs", "Get*(int)", "old\nint broken;", "outside comments")]
    [TestCase("Store.vb", "Get*(Integer)", "old\nDim field As Integer", "outside comments")]
    [TestCase("Store.cs", "Get*(int)", "A & B", "XML documentation")]
    [TestCase("Store.vb", "Get*(Integer)", "A & B", "XML documentation")]
    public async Task Comments_KeepBoundariesAndXmlChecks(string path, string selector, string replacement, string reason)
    {
        var output = await TestCli.Run(_root, ["--summary", "edit", path, "--in=2", selector,
            "--replace-comment=2", "Old", replacement, "--apply"], 1);
        Assert.That(output, Does.Contain(reason).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(CSharp));
        Assert.That(File.ReadAllText(_vb), Is.EqualTo(Basic));
    }

    [TestCase("--before", true)]
    [TestCase("--after", true)]
    [TestCase("--before", false)]
    [TestCase("--after", false)]
    public async Task Insertions_KeepIndentAndIgnoreComments(string option, bool pattern)
    {
        var arguments = new List<string> { "--summary", "edit", "Store.cs" };
        var insertion = new List<string> { option, "Run();", "id++;" };
        arguments.AddRange(pattern
            ? ["--in=2", "Get*(int)", .. insertion]
            : ["--in", "GetNext(int)", .. insertion, "--in", "GetFirst", .. insertion]);
        arguments.AddRange(["--next", "Store.vb", "--in=2", "get*(integer)", option, "Run()", "id += 1"]);

        var output = await TestCli.Run(_root, [.. arguments, "--apply"], 0);
        Assert.That(output, Does.Contain("4 insertions. Verified 2 files"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(Insert(CSharp, "Run();", "id++;", option)));
        var expected = Insert(Basic, "Run()", "id += 1", option);
        Assert.That(File.ReadAllText(_vb), Is.EqualTo(expected));
    }

    private static string Insert(string source, string anchor, string snippet, string option)
    {
        var newline = source.Contains("\r\n") ? "\r\n" : "\n";
        var line = newline + "        " + anchor;
        var addition = newline + "        " + snippet;
        var last = source.LastIndexOf("<summary>", StringComparison.Ordinal);
        return source[..last].Replace(line, option == "--before" ? addition + line : line + addition) + source[last..];
    }

    [TestCase("--in=2", "Get*(int)")]
    [TestCase("--in", "GetFirst")]
    public async Task Between_CannotHideTheClosingAnchorInAComment(string option, string method)
    {
        var output = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", option, method,
            "--between", "// Old Run();", "return", " id++; ", "--apply"], 1);
        Assert.That(output, Does.Contain("anchor").And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(CSharp));
    }

    [Test]
    public async Task Between_ReplacesOnlyTheSelectedSections()
    {
        const string source = "class C { int GetA() => 1 + 2; int GetB() => 1 + 2; }";
        File.WriteAllText(_cs, source);
        var success = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", "--in=2", "Get?",
            "--between", "1", "2", " * ", "--apply"], 0);
        Assert.That(success, Does.Contain("replaced 2 sections"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(source.Replace(" + ", " * ")));
    }

    [TestCase("Store.cs", "Get*(int)", "// Old Run();", "return", "\n        id++;\n        ")]
    [TestCase("Store.vb", "Get*(Integer)", "' Old Run()", "Return", "\n        id += 1\n        ")]
    public async Task Between_PreservesLineCommentAnchorsWithExplicitNewlines(
        string file,
        string method,
        string start,
        string end,
        string text)
    {
        var path = Path.Combine(_root, file);
        var original = File.ReadAllText(path);
        var replacement = text.ReplaceLineEndings("\n");
        await TestCli.Run(_root, ["edit", file, "--in=2", method, "--between", start, end, replacement, "--apply"], 0);

        var normalized = original.ReplaceLineEndings("\n");
        var old = file == "Store.cs" ? "\n        Run();\n        return" : "\n        Run()\n        Return";
        Assert.That(File.ReadAllText(path).ReplaceLineEndings("\n"), Is.EqualTo(normalized.Replace(old, replacement + end)));
    }

    [TestCase("--after", "var text = @\"line\nbreak\";", "multiline")]
    [TestCase("--before", "} void Other() {", "boundary")]
    [TestCase("--after", "invalid statement(", "syntax")]
    public async Task Insertions_RejectUnsafeOrBrokenChanges(string option, string snippet, string reason)
    {
        var output = await TestCli.Run(_root, ["edit", "Store.cs", "--in=2", "Get*(int)", option,
            "Run();", snippet, "--apply"], 1);
        Assert.That(output, Does.Contain(reason));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(CSharp));
    }

    [Test]
    public async Task Counts_SeparateMethodAndReplacementCountsInExpandedPathOrder()
    {
        var first = Path.Combine(_root, "PageA.cs");
        var last = Path.Combine(_root, "PageB.cs");
        const string firstSource = "class A { int Get(int x) => x + 1 + 1; }";
        const string lastSource = "class B { int GetA(int x) => x + 1; int GetB(int x) => x - 1; }";
        File.WriteAllText(last, lastSource);
        File.WriteAllText(first, firstSource);
        var args = new List<string> { "--summary", "edit", "Page*.cs", "--in=1,2", "Get*(int)", "--replace=2,1", "1", "5" };

        var preview = await TestCli.Run(_root, [.. args, "--preview"], 0);
        Assert.That(preview, Does.Contain("PageA.cs matched 1 method").And.Contain("PageB.cs matched 2 methods"));
        var result = await TestCli.Run(_root, [.. args, "--apply"], 0);
        Assert.That(result, Does.Contain("4 replacements. Verified 2 files"));
        Assert.That(File.ReadAllText(first), Is.EqualTo(firstSource.Replace("1", "5")));
        Assert.That(File.ReadAllText(last), Is.EqualTo(lastSource.Replace("1", "5")));
    }

    [TestCase("--in=2,2,2", "resolved file")]
    [TestCase("--in=2,0", "positive method count")]
    [TestCase("--in=2,", "positive method count")]
    [TestCase("--in=2,1", "but found 2")]
    public async Task InvalidCounts_BlockTheWholeBatch(string option, string reason)
    {
        var file = Path.Combine(_root, "Copy.cs");
        File.WriteAllText(file, CSharp);
        var error = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", "Copy.cs", option, "Get*(int)",
            "--replace-comment=2", "Old", "New", "--apply"], 1);

        Assert.That(error, Does.Contain(reason).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(CSharp));
        Assert.That(File.ReadAllText(file), Is.EqualTo(CSharp));
    }

    [Test]
    public async Task IdenticalPatternCounts_PreviewEveryPathAndKeepDetailsAvailable()
    {
        for (var index = 1; index <= 3; index++)
        {
            File.WriteAllText(Path.Combine(_root, $"Page{index}.cs"), CSharp);
        }

        var args = new List<string> { "Page*.cs", "--in", "Get*(int)", "--replace-comment=2", "Old", "New", "--preview" };
        var preview = await TestCli.Run(_root, ["edit", .. args], 0);
        Assert.That(preview, Does.Contain("Each file matched 2 methods for 'Get*(int)'"));
        var detailed = await TestCli.Run(_root, ["edit", "--details", .. args], 0);
        Assert.That(detailed, Does.Not.Contain("Each file").And.Contain("GetFirst:").And.Contain("GetNext:"));
        for (var index = 1; index <= 3; index++)
        {
            Assert.That(preview, Does.Contain($"Would change Page{index}.cs"));
            Assert.That(detailed, Does.Contain($"Page{index}.cs matched 2 methods"));
            Assert.That(File.ReadAllText(Path.Combine(_root, $"Page{index}.cs")), Is.EqualTo(CSharp));
        }
    }
}
