using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class CommentCliTests
{
    private const string CSharp = """
        public class Store
        {
            /// <summary>Load yesterday</summary>
            public string Read(int id)
            {
                // Load yesterday
                return "Load yesterday";
            }

            /// <summary>Load yesterday</summary>
            public string Read() => "second";
        }
        """;

    private const string Basic = """
        Public Class Store
            ''' <summary>Load yesterday</summary>
            Public Function Read(id As Integer) As String
                ' Load yesterday
                Return "Load yesterday"
            End Function

            ''' <summary>Load yesterday</summary>
            Public Function Read() As String
                Return "second"
            End Function
        End Class
        """;

    private string _root = string.Empty;
    private string _client = string.Empty;
    private string _cs = string.Empty;
    private string _vb = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-comments-").FullName;
        _client = Directory.CreateDirectory(Path.Combine(_root, "Client")).FullName;
        var project = Directory.CreateDirectory(Path.Combine(_root, "Other checkout")).FullName;
        File.WriteAllText(Path.Combine(_client, "Client.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(project, "Shop.csproj"), "<Project/>");
        _cs = Path.Combine(project, "Store.cs");
        _vb = Path.Combine(project, "Store.vb");
        File.WriteAllText(_cs, CSharp);
        File.WriteAllText(_vb, Basic, Encoding.Unicode);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task ReplaceComment_UpdatesOnlyTheSelectedOverloadsAndPreservesEncodings(string mode)
    {
        var output = await TestCli.Run(_client, ["--summary", "edit", _cs, "--in", "Store.Read(int)",
            "--replace-comment=2", "yesterday", "today", "--next", "../Other checkout/Store.vb",
            "--in", "store.read(INTEGER)", "--replace-comment=2", "yesterday", "today", mode], 0);

        var apply = mode == "--apply";
        var expectedCs = UpdateFirstTwoComments(CSharp);
        var expectedVb = UpdateFirstTwoComments(Basic);
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(apply ? expectedCs : CSharp));
        var expected = Encoding.Unicode.GetBytes(apply ? expectedVb : Basic);
        Assert.That(File.ReadAllBytes(_vb), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(expected)));
        Assert.That(output.Contains("4 comment replacements"), Is.EqualTo(apply));
        Assert.That(output.Contains("Verified 2 files"), Is.EqualTo(apply));
    }

    private static string UpdateFirstTwoComments(string source)
    {
        var returnStart = source.IndexOf("\"Load yesterday\"", StringComparison.Ordinal);
        return source[..returnStart].Replace("yesterday", "today") + source[returnStart..];
    }

    [Test]
    public async Task InspectComments_ListsOnlyAttachedDocsAndBodyCommentsAcrossFiles()
    {
        var output = await TestCli.Run(_client, ["inspect", _cs, "Read(int)", "--comments", "--next",
            _vb, "--in", "Read(Integer)", "--comments"], 0);

        Assert.That(output, Does.Contain("L3 /// <summary>").And.Contain("L6 // Load yesterday"));
        Assert.That(output, Does.Contain("L2 ''' <summary>").And.Contain("L4 ' Load yesterday"));
        Assert.That(output.Split("yesterday"), Has.Length.EqualTo(5));
        Assert.That(output, Does.Not.Contain("return").And.Not.Contain("Return").And.Not.Contain("second"));
    }

    [TestCase("A.cs", "class A { string s = \"// old\"; /* old */ int old; }", "/* old */", "/* new */")]
    [TestCase("A.cs", "class A { string s = \"\"\"/* old */\"\"\"; } // old", "} // old", "} // new")]
    [TestCase("A.vb", "Module A\nDim s = \"' old\" ' old\nEnd Module", "\" ' old", "\" ' new")]
    [TestCase("A.vb", "Module A\nDim x = <a>' old</a>\nREM old\nEnd Module", "REM old", "REM new")]
    public async Task ReplaceComment_IgnoresCodeStringsAndXmlLiterals(string file, string source, string oldText, string newText)
    {
        var path = Path.Combine(_root, file);
        File.WriteAllText(path, source);
        await TestCli.Run(_client, ["edit", path, "--replace-comment", "old", "new", "--apply"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace(oldText, newText)));
    }

    [TestCase("A.cs", "interface I {\n    /// <summary>Old</summary>\n    void Run();\n}")]
    [TestCase("A.vb", "Interface I\n    ''' <summary>Old</summary>\n    Sub Run()\nEnd Interface")]
    public async Task ReplaceComment_CanTargetDocumentationOnDeclarationsWithoutBodies(string file, string source)
    {
        var path = Path.Combine(_root, file);
        File.WriteAllText(path, source);
        await TestCli.Run(_client, ["edit", path, "--in", "I.Run()", "--replace-comment", "Old", "New", "--apply"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("Old", "New")));
    }

    [TestCase("A.cs", "class A { /* note */ }", "*/ int x; /*")]
    [TestCase("A.cs", "class A { // note\n}", "note\n    int field;")]
    [TestCase("A.vb", "Class A\n    ' note\nEnd Class", "note\n    Dim field As Integer")]
    public async Task ReplaceComment_RejectsEscapingTheCommentBeforeAnyWrite(string file, string source, string replacement)
    {
        var path = Path.Combine(_root, file);
        File.WriteAllText(path, source);
        var error = await TestCli.Run(_client, ["edit", _cs, "--replace", "second", "third",
            "--next", path, "--replace-comment", "note", replacement, "--apply"], 1);

        Assert.That(error, Does.Contain("comment").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(CSharp));
    }

    [TestCase("Read", "yesterday")]
    [TestCase("Read()", "second")]
    [TestCase("Read(int)", "yesterday")]
    public async Task ReplaceComment_RejectsAmbiguityAndStringOnlyMatches(string method, string oldText)
    {
        var error = await TestCli.Run(_client, ["edit", _cs, "--in", method, "--replace-comment", oldText, "today", "--apply"], 1);

        Assert.That(error, Does.Not.Contain("Verified").And.Not.Contain("Usage:"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(CSharp));
    }

    [Test]
    public async Task ReplaceComment_AppliesPerFileCountsAndCanChainCodeEdits()
    {
        File.WriteAllText(_vb, "' yesterday");
        await TestCli.Run(_client, ["edit", _cs, _vb, "--replace-comment=3,1", "yesterday", "today",
            "--next", _cs, "--in", "Read(int)", "--replace", "\"Load yesterday\"", "\"active\"", "--apply"], 0);

        var expected = CSharp.Replace("\"Load yesterday\"", "\"active\"").Replace("yesterday", "today");
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(_vb), Is.EqualTo("' today"));
    }

    [Test]
    public async Task ReplaceComment_DoesNotLeaveAnUnterminatedCommentAtEndOfFile()
    {
        const string original = "class Store {} /* note */";
        File.WriteAllText(_cs, original);
        var result = await TestCli.Run(_client, ["edit", _cs, "--replace-comment", "*/", "end", "--apply"], 1);

        Assert.That(result, Does.Contain("CS1035").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(_cs), Is.EqualTo(original));
    }

    [TestCase("Store.cs", "Read(int)")]
    [TestCase("Store.vb", "Read(Integer)")]
    public async Task ReplaceComment_ProtectsValidXmlEvenWithAnUnrelatedMalformedSummary(string file, string method)
    {
        var path = Path.Combine(_root, "Other checkout", file);
        var source = File.ReadAllText(path);
        var last = source.LastIndexOf("<summary>", StringComparison.Ordinal);
        var original = source[..last] + source[last..].Replace("Load yesterday", "Unrelated & invalid");
        File.WriteAllText(path, original);

        var error = await TestCli.Run(_client, ["edit", path, "--in", method,
            "--replace-comment", "<summary>Load yesterday", "<summary>Read & write", "--apply"], 1);

        Assert.That(error, Does.Contain("XML").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));

        await TestCli.Run(_client, ["edit", path, "--in", method,
            "--replace-comment", "<summary>Load yesterday", "<summary>Read &amp; write", "--apply"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(original.Replace("<summary>Load yesterday", "<summary>Read &amp; write")));
    }

    [TestCase("Store.cs", "///")]
    [TestCase("Store.vb", "'''")]
    public async Task ReplaceComment_HandlesMultilineXmlAndKeepsCrLf(string file, string marker)
    {
        var path = Path.Combine(_root, "Other checkout", file);
        var doc = $"<summary>\n    {marker} First\n    {marker} </summary>";
        var source = File.ReadAllText(path).Replace("<summary>Load yesterday</summary>", doc).ReplaceLineEndings("\r\n");
        File.WriteAllText(path, source);

        await TestCli.Run(_client, ["edit", path, "--replace-comment=2", doc, doc.Replace("First", "Revised"), "--apply"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("First", "Revised")));
    }

    [Test]
    public async Task InspectComments_FileListsIncludeBothLanguagesWithoutExposingSourceLines()
    {
        var output = await TestCli.Run(_client, ["inspect", _cs, _vb, "--comments"], 0);

        Assert.That(output, Does.Contain("Store.cs").And.Contain("Store.vb").And.Not.Contain("second"));
        Assert.That(output.Split("yesterday"), Has.Length.EqualTo(7));
    }

    [TestCase("--outline", "--comments")]
    [TestCase("Read(int)", "Read()")]
    [TestCase("", "--comments")]
    public async Task InspectComments_RejectsAmbiguousOrMissingScopes(string first, string second)
    {
        var arguments = new List<string> { "inspect", _cs, first, second };
        if (second != "--comments")
        {
            arguments.Add("--comments");
        }

        var error = await TestCli.Run(_client, arguments, 1);
        Assert.That(error, Does.Not.Contain("yesterday").And.Not.Contain("Unhandled exception"));
    }
}
