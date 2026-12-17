using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class ScopedCliTests
{
    private const string Source = "class A\n{\n    int cap = 25;\n    int Upper(int n) => n + 25;\n    int Lower(int n) { return n + 25; }\n}";
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-scope-").FullName;
        _path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(_path, Source);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("A.cs", "--before", "Next();\n    Run(); // reason")]
    [TestCase("A.cs", "--after", "Run(); // reason\n    Next();")]
    [TestCase("A.cs", "--replace", "Run(); // reason\n    Next();")]
    [TestCase("A.vb", "--before", "NextCall()\n    Run() ' reason")]
    [TestCase("A.vb", "--after", "Run() ' reason\n    NextCall()")]
    [TestCase("A.vb", "--replace", "Run() ' reason\n    NextCall()")]
    public async Task ScopedAnchor_MatchesCodeAndKeepsItsTrailingComment(string file, string operation, string expected)
    {
        var csharp = file == "A.cs";
        var original = csharp ? "Run(); // reason" : "Run() ' reason";
        var next = csharp ? "Next();" : "NextCall()";
        var source = csharp
            ? $"class A {{ void Save() {{\n    // {original}\n    {original}\n}} }}"
            : $"Class A\nSub Save()\n    ' {original}\n    {original}\nEnd Sub\nEnd Class";
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);
        var insertion = operation == "--replace" ? original + "\n" + next : next;

        await TestCli.Run(_directory, ["edit", file, "--in", "Save", operation, original, insertion, "--apply"], 0);

        var revised = source.Replace("\n    " + original, "\n    " + expected);
        Assert.That(File.ReadAllText(path), Is.EqualTo(revised));
    }

    [TestCase("--after", "Run(); // rea", "Next();")]
    [TestCase("--before", "Run(); // hidden", "Next();")]
    [TestCase("--replace", "Run(); // reason", "Run(); // changed")]
    [TestCase("--replace", "Run(); // reason", "Run(); // reason changed")]
    [TestCase("--replace", " // reason", " // reason\nNext();")]
    public async Task ScopedAnchor_RejectsPartialOrEditedComments(string operation, string anchor, string text)
    {
        const string source = "class A { void Save() {\n    // Run(); // hidden\n    Run(); // reason\n} }";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Save", operation, anchor, text, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("--before", "Log();\n    Start();\n    End();")]
    [TestCase("--after", "Start();\n    Log();\n    End();")]
    [TestCase("--between", "Start(); Log(); End();")]
    public async Task ScopedAnchors_IgnoreStringsAndComments(string operation, string expected)
    {
        const string prefix = "class A { void Run() {\n    var label = \"Start(); End();\";\n    // Start(); End();\n    ";
        const string suffix = "\n} }";
        File.WriteAllText(_path, prefix + "Start();\n    End();" + suffix);
        var arguments = new List<string> { "edit", "A.cs", "--in", "Run", operation, "Start();" };
        if (operation == "--between")
        {
            arguments.AddRange(["End();", " Log(); "]);
        }
        else
        {
            arguments.Add("Log();");
        }

        arguments.Add("--apply");
        await TestCli.Run(_directory, arguments, 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(prefix + expected + suffix));
    }

    [TestCase("--before", "Start();")]
    [TestCase("--after", "End();")]
    public async Task ScopedInsertion_RefusesEmbeddedAnchor(string operation, string anchor)
    {
        const string source = "class A { void Run() {\n    var label = \"Start();\";\n    // End();\n} }";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Run", operation, anchor, "Log();", "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [Test]
    public async Task ScopedBetween_KeepsExplicitCommentMarkers()
    {
        const string source = "class A { void Run() { /*start*/ Old(); /*end*/ } }";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Run", "--between", "/*start*/", "/*end*/", " New(); ", "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace("Old", "New")));
    }

    [Test]
    public async Task Inspect_GroupsOutlinesAndSelectedMethodsByPath()
    {
        var legacy = Path.Combine(_directory, "B.vb");
        const string vb = "Public Class B\nPublic Property Name As String\nEnd Class";
        File.WriteAllText(legacy, vb);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "Upper", "B.vb", "A.cs", "Lower"], 0);

        var lines = output.TrimEnd().ReplaceLineEndings("\n");
        Assert.That(lines, Is.EqualTo("""
            A.cs
            int Upper(int n) => n + 25;
            B.vb
            1-3 Public Class B
            2 Public Property Name As String
            A.cs
            int Lower(int n) { return n + 25; }
            """.ReplaceLineEndings("\n")));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
        Assert.That(File.ReadAllText(legacy), Is.EqualTo(vb));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Inspect_SharesAPathAcrossMethodSelectors(bool outline)
    {
        const string vb = "Class B\nFunction Load() As Integer\nReturn 1\nEnd Function\nEnd Class";
        File.WriteAllText(Path.Combine(_directory, "B.vb"), vb);
        var arguments = new List<string> { "inspect", "A.cs" };
        if (outline)
        {
            arguments.Add("--outline");
        }

        arguments.AddRange(["Upper(int)", "Lower", "B.vb", "--outline", "Load"]);
        var output = await TestCli.Run(_directory, arguments, 0);

        var lines = output.ReplaceLineEndings("\n").Split('\n');
        Assert.That(lines, Has.Exactly(1).EqualTo("A.cs"));
        Assert.That(lines.Contains("1-6 class A"), Is.EqualTo(outline));
        Assert.That(lines, Does.Contain("int Upper(int n) => n + 25;"));
        Assert.That(lines, Does.Contain("int Lower(int n) { return n + 25; }"));
        Assert.That(lines, Has.Exactly(1).EqualTo("B.vb"));
        Assert.That(lines, Does.Contain("1-5 Class B"));
        Assert.That(lines, Does.Contain("Return 1"));
    }

    [Test]
    public async Task Inspect_ReportsTheFailingFile()
    {
        File.WriteAllText(Path.Combine(_directory, "B.cs"), Source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "Upper", "B.cs", "--outline", "Lower", "Missing"], 1);

        Assert.That(output, Does.Contain("A.cs").And.Contain("B.cs:").And.Contain("Missing"));
        Assert.That(output, Does.Contain("1-6 class A").And.Contain("int Lower(int n) { return n + 25; }"));
    }

    [TestCase("A.cs", "class A { double Read(int size25) => 125 + 25.5 + 25L + 0x25 + 1e25 + 2_25 + size25 + 25; }")]
    [TestCase("A.vb", "Class A\nFunction Read(size25 As Integer) As Double\nReturn 125 + 25.5 + 25L + &H25 + 1E25 + 2_25 + size25 + 25\nEnd Function\nEnd Class")]
    public async Task Scope_OnlyCountsCompleteNumbers(string file, string source)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", file, "--in", "Read", "--replace", "25", "30",
            "--replace", "25.5", "27.5", "--apply"], 0);

        var expected = source.Replace("size25 + 25", "size25 + 30").Replace("25.5", "27.5");
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("A.cs", "class A { int Read() => 125; }")]
    [TestCase("A.vb", "Class A\nFunction Read() As Integer\nReturn 125\nEnd Function\nEnd Class")]
    public async Task Scope_RejectsPartialNumbersBeforeWritingAnyGroup(string file, string source)
    {
        var first = Path.Combine(_directory, "First.cs");
        File.WriteAllText(first, Source);
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", "First.cs", "--in", "Upper", "--replace", "25", "30",
            "--next", file, "--in", "Read", "--replace", "25", "30", "--apply"], 1);

        Assert.That(error, Does.Contain("literal").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(first), Is.EqualTo(Source));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("A.cs", "// return 25;")]
    [TestCase("A.cs", "/* return 25; */")]
    [TestCase("A.cs", "var text = \"return 25;\";")]
    [TestCase("A.cs", "var text = $\"return 25;\";")]
    [TestCase("A.vb", "' return 25;")]
    [TestCase("A.vb", "REM return 25;")]
    [TestCase("A.vb", "Dim text As String = \"return 25;\"")]
    public async Task Scope_RejectsCommentAndStringOnlyMatches(string file, string line)
    {
        var path = Path.Combine(_directory, file);
        var source = file == "A.cs"
            ? $"class A {{ int Read() {{ {line}\nreturn 26; }} }}"
            : $"Class A\nFunction Read() As Integer\n{line}\nReturn 26\nEnd Function\nEnd Class";
        File.WriteAllText(path, source);

        foreach (var mode in new List<string> { "--preview", "--apply" })
        {
            var output = await TestCli.Run(_directory, ["edit", file, "--in", "Read", "--replace", "return 25;", "return 80;", mode], 1);

            Assert.That(output, Does.Contain("comments or string").And.Contain("--replace-comment").And.Not.Contain("Verified"));
            Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        }
    }

    [TestCase("A.cs", "class A { int Read() { var text = \"25\"; /* 25 */ return 25 + 25; } }")]
    [TestCase("A.vb", "Class A\nFunction Read() As Integer\nDim text = \"25\" ' 25\nReturn 25 + 25\nEnd Function\nEnd Class")]
    public async Task Scope_CountsOnlyCodeWhenTheLiteralAlsoOccursInText(string file, string source)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", file, "--in", "Read", "--replace=2", "25", "80", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("25 + 25", "80 + 80")));
    }

    [TestCase("' 25\u0085Return ")]
    [TestCase("REM 25\u2028Return ")]
    [TestCase("' 25\u2029Return ")]
    [TestCase("Dim [Rem] = 0\nReturn [Rem] + ")]
    public async Task Scope_DoesNotExtendVbCommentsIntoCode(string prefix)
    {
        var path = Path.Combine(_directory, "A.vb");
        var source = $"Class A\nFunction Read() As Integer\n{prefix}25 ' 25\nEnd Function\nEnd Class";
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", "A.vb", "--in", "Read", "--replace", "25", "80", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("25 ' 25", "80 ' 25")));
    }

    [Test]
    public async Task Scope_AllowsWholeVbStringsAndPreservesCommentsAcrossMatches()
    {
        const string expression = "\"a\"\"b\" & \"c\"";
        var line = $"        value &= {expression} ' {expression}\n";
        var source = $"Class A\n    Sub Read()\n        Dim value = \"\"\n{line}{line}    End Sub\nEnd Class";
        var path = Path.Combine(_directory, "A.vb");
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", "A.vb", "--in", "Read", "--replace=2", expression, "\"new\"", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace($"value &= {expression}", "value &= \"new\"")));
    }

    [TestCase("A.cs", "class A { string Read() => \"old\"; }")]
    [TestCase("A.vb", "Class A\nFunction Read() As String\nReturn \"old\"\nEnd Function\nEnd Class")]
    public async Task Scope_PlainStringRetryIncludesBothQuotes(string file, string source)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", file, "--in", "Read", "--replace", "old", "new", "--apply"], 1);

        Assert.That(error, Does.Contain("quotes in both arguments").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["edit", file, "--in", "Read", "--replace", "\"old\"", "\"new\"", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("old", "new")));
    }

    [Test]
    public async Task Scope_ExplainsWhyTheSignatureDidNotMatch()
    {
        var output = await TestCli.Run(_directory,
            ["edit", "A.cs", "--in", "Upper", "--replace", "Upper(int n)", "Upper(int x)", "--apply"], 1);

        Assert.That(output, Does.Contain("--in excludes the signature"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }

    [Test]
    public async Task Inspect_FolderOutlinesOnlyTopLevelSourceFiles()
    {
        var child = Directory.CreateDirectory(Path.Combine(_directory, "Nested"));
        File.WriteAllText(Path.Combine(child.FullName, "Hidden.cs"), Source);
        File.WriteAllText(Path.Combine(_directory, "Notes.txt"), "Ignore");
        File.WriteAllText(Path.Combine(_directory, "B.vb"), "Public Class B\nEnd Class");

        var output = await TestCli.Run(_directory, ["inspect", "."], 0);

        Assert.That(output, Does.Contain("A.cs").And.Contain("class A").And.Contain("B.vb").And.Contain("Class B"));
        Assert.That(output, Does.Not.Contain("Hidden").And.Not.Contain("Notes").And.Not.Contain("25"));
    }

    [TestCase(0)]
    [TestCase(13)]
    public async Task Inspect_FolderRejectsEmptyOrOversizedSelectionsWithoutPartialResults(int count)
    {
        var child = Directory.CreateDirectory(Path.Combine(_directory, "Group"));
        for (var index = 0; index < count; index++)
        {
            File.WriteAllText(Path.Combine(child.FullName, $"File{index}.cs"), Source);
        }

        var output = await TestCli.Run(_directory, ["inspect", "Group"], 1);

        Assert.That(output, Does.Contain("find Name").And.Not.Contain("class A"));
    }

    [Test]
    public async Task Help_LiteralTextStillReachesInspectAndEdit()
    {
        File.WriteAllText(_path, Source.Replace("n + 25;", "n + /* --help */ 25;"));

        var inspect = await TestCli.Run(_directory, ["inspect", "A.cs", "Upper", "--around", "--help"], 0);
        var edit = await TestCli.Run(_directory, ["edit", "A.cs", "--replace", "cap", "--help"], 1);

        Assert.That(inspect, Does.Contain("n + /* --help */ 25;"));
        Assert.That(edit, Does.Contain("No mode. Preview only."));
    }

    [Test]
    public async Task Outline_ReportsRangesWithoutInitializersOrBodies()
    {
        var output = await TestCli.Run(_directory, ["inspect", "A.cs"], 0);

        Assert.That(output, Does.Contain("1-6 class A").And.Contain("  3 int cap").And.Contain("  4 int Upper(int n)"));
        Assert.That(output, Does.Not.Contain("25"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Scope_StaysActiveUntilAnotherMethodOrFileGroup(string mode, bool apply)
    {
        var other = Path.Combine(_directory, "B.cs");
        File.WriteAllText(other, Source);
        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Upper", "--replace", "25", "80", "--replace", "+", "-",
            "--in", "Lower", "--between", "n +", ";", " 5", "--next", "B.cs", "--replace", "cap", "limit", mode], 0);

        var expected = Source.Replace("=> n + 25", "=> n - 80").Replace("return n + 25", "return n + 5");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(apply ? expected : Source));
        Assert.That(File.ReadAllText(other), Is.EqualTo(apply ? Source.Replace("cap", "limit") : Source));
    }

    [TestCase("--in", "Upper", "--replace", "cap", "limit")]
    [TestCase("--in", "Lower", "--replace", "25", "3; } int Bad() { return 1")]
    [TestCase("--in", "Upper", "--replace", "25", "3; int Bad() => 4")]
    [TestCase("--in", "Upper", "--replace", "25", "3 /*")]
    [TestCase("--in", "Missing", "--replace", "25", "80")]
    [TestCase("--in", "Upper", "--property", "int Id")]
    [TestCase("--in", "")]
    [TestCase("--properties")]
    [TestCase("--rename", "cap", "limit")]
    [TestCase("--extract", "Helper")]
    public async Task InvalidScopeOrArgumentsLeaveFileUntouched(params string[] changes)
    {
        await TestCli.Run(_directory, ["edit", "A.cs", .. changes, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }

    [TestCase("A.cs", "string Name = string.Empty", "string Name { get; set; } = string.Empty;")]
    [TestCase("A.cs", "string Name", "string Name { get; set; }")]
    [TestCase("A.cs", "String Name", "String Name { get; set; }")]
    [TestCase("A.cs", "(int X, int Y) Point", "(int X, int Y) Point { get; set; }")]
    [TestCase("A.cs", "string? Name", "string? Name { get; set; }")]
    [TestCase("A.cs", "global::System.String Name", "global::System.String Name { get; set; }")]
    [TestCase("A.cs", "object Tag", "object Tag { get; set; }")]
    [TestCase("A.cs", "string Name = \"\"", "string Name { get; set; } = \"\";")]
    [TestCase("A.cs", "string Name = \"A=B\"", "string Name { get; set; } = \"A=B\";")]
    [TestCase("A.cs", "object Tag = new object()", "object Tag { get; set; } = new object();")]
    [TestCase("B.vb", "object Tag", "Tag As Object")]
    [TestCase("B.vb", "string Name", "Name As String")]
    [TestCase("B.vb", "int Id", "Id As Integer")]
    [TestCase("B.vb", "string Name = \"\"", "Name As String = \"\"")]
    [TestCase("B.vb", "Name As String = Nothing", "Name As String = Nothing")]
    [TestCase("B.vb", "Name As String = String.Empty", "Name As String = String.Empty")]
    public async Task Properties_UseOnlyRequestedInitializers(string path, string declaration, string expected)
    {
        if (path.EndsWith(".vb"))
        {
            File.WriteAllText(Path.Combine(_directory, path), "Public Class B\nEnd Class");
        }

        await TestCli.Run(_directory, ["edit", path, "--property", declaration, "--apply"], 0);

        var lines = File.ReadAllLines(Path.Combine(_directory, path)).Select(line => line.Trim());
        var prefix = path.EndsWith(".vb") ? "Public Property " : "public ";
        Assert.That(lines, Does.Contain(prefix + expected));
    }

    [TestCase("--apply", true)]
    [TestCase("--preview", false)]
    public async Task InspectAndEdit_OnlyApplyChangesTheSelectedMethod(string mode, bool apply)
    {
        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "--outline", "Upper"], 0);
        Assert.That(output, Does.Contain("class A").And.Contain("=> n + 25;"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Upper", "--replace", "25", "80", mode], 0);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(apply ? Source.Replace("=> n + 25", "=> n + 80") : Source));
    }

    [TestCase("A.cs(4,2): error CS0123: bad", "Build FAILED.", 1)]
    [TestCase("A.vb(4,2): warning BC1234: note", "Build succeeded.", 0)]
    [TestCase("MSBUILD : error MSB1234: bad", "Build succeeded.", 1)]
    [TestCase("", "", 1)]
    public async Task Diagnostics_DeduplicatesAndRequiresSuccess(string diagnostic, string summary, int status)
    {
        var input = $"noise\n{diagnostic}\n{summary}\n{diagnostic}\n";
        var output = await TestCli.Run(_directory, ["diagnostics"], status, input);

        Assert.That(output, Does.Not.Contain("noise"));
        if (diagnostic.Length > 0)
        {
            Assert.That(output.Split(diagnostic), Has.Length.EqualTo(2));
        }
    }

    [Test]
    public async Task Inspect_SharesTheEditScopeAcrossPathsUntilNext()
    {
        File.WriteAllText(Path.Combine(_directory, "B.cs"), Source);
        File.WriteAllText(Path.Combine(_directory, "C.vb"), "Class C\nSub Read(n As Integer)\nLog(n)\nEnd Sub\nEnd Class");

        var output = await TestCli.Run(_directory,
            ["inspect", "A.cs", "B.cs", "--in", "Upper(int)", "--around", "25",
                "--next", "C.vb", "--in", "Read(Integer)", "--around", "Log"], 0);

        Assert.That(output, Does.Contain("A.cs").And.Contain("B.cs").And.Contain("C.vb"));
        Assert.That(output.Split("n + 25"), Has.Length.EqualTo(3));
        Assert.That(output, Does.Contain("Log(n)").And.Not.Contain("Lower"));
    }

    [TestCase("A.cs --in")]
    [TestCase("A.cs --in --around 25")]
    [TestCase("A.cs --in Upper --next")]
    [TestCase("A.cs --in Upper --next --in Lower")]
    public async Task Inspect_RejectsIncompleteGroups(string arguments)
    {
        var output = await TestCli.Run(_directory, ["inspect", .. arguments.Split(' ')], 1);

        Assert.That(output, Does.Contain("--in").And.Not.Contain("n + 25"));
    }

    [Test]
    public async Task Inspect_WithoutInStillAppliesMethodsToTheLastPathOnly()
    {
        File.WriteAllText(Path.Combine(_directory, "B.cs"), Source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "B.cs", "Upper", "--around", "25"], 0);

        Assert.That(output, Does.Contain("1-6 class A").And.Contain("Lower").And.Contain("B.cs"));
        Assert.That(output.Split("n + 25"), Has.Length.EqualTo(2));
    }
}
