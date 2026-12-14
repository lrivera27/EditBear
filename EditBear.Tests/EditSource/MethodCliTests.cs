using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class MethodCliTests
{
    private const string Overloads = "class A { int Get() => 1; int Get(int value) => value; }";
    private const string Block = "class A { int Get() { return 1; } }";
    private const string Conditional = "class A {\n#if DEBUG\nint Get() => 1;\n#else\nint Get() => 2;\n#endif\n}";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-method-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("A.cs", "class A\n{\n    void Read()\n    {", "    }\n    void Other() { Target(); }\n}")]
    [TestCase("A.vb", "Class A\n    Sub Read()", "    End Sub\n    Sub Other()\n        Target()\n    End Sub\nEnd Class")]
    public async Task InspectAround_ShowsOnlyNineLinesWithinTheMethod(string file, string head, string tail)
    {
        var path = Path.Combine(_directory, file);
        var lines = Enumerable.Range(1, 13).Select(number => number == 7 ? "        Target()" : $"        Step{number}()");
        var body = string.Join("\n", lines.Select(line => file.EndsWith(".cs") ? line + ";" : line));
        var source = $"{head}\n{body}\n{tail}".ReplaceLineEndings("\r\n");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["inspect", file, "Read()", "--around", "Target"], 0);

        var first = head.Split('\n').Length + 3;
        var excerpt = string.Join("\n", source.ReplaceLineEndings("\n").Split('\n').Skip(first - 1).Take(9));
        Assert.That(output.ReplaceLineEndings("\n").TrimEnd(), Is.EqualTo($"L{first}-{first + 8}\n{excerpt}"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task InspectAround_MergesNearbyHitsAndKeepsEachFileSeparate()
    {
        File.WriteAllText(Path.Combine(_directory, "A.cs"), "class A\n{\n    void Read() {\n        Run();\n        Run();\n    }\n}");
        File.WriteAllText(Path.Combine(_directory, "B.vb"), "Class B\n    Sub Read()\n        Log()\n    End Sub\nEnd Class");

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "Read", "--around", "Run", "B.vb", "Read", "--around", "Log"], 0);

        Assert.That(output, Does.Contain("A.cs").And.Contain("L3-6").And.Contain("B.vb").And.Contain("L2-4"));
        Assert.That(output.Split("Run();"), Has.Length.EqualTo(3));
        Assert.That(output, Does.Not.Contain("End Class"));
    }

    [Test]
    public async Task InspectAround_LimitsSeparateWindowsAndReportsMoreHits()
    {
        var gap = string.Concat(Enumerable.Repeat("    Next();\n", 11));
        var body = $"    Hit(1);\n{gap}    Hit(2);\n{gap}    Hit(3);";
        File.WriteAllText(Path.Combine(_directory, "A.cs"), $"class A {{\nvoid Read() {{\n{body}\n}}\n}}");

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "Read", "--around", "Hit"], 0);

        Assert.That(output, Does.Contain("L2-7").And.Contain("L11-19").And.Contain("More matches").And.Not.Contain("Hit(3)"));
    }

    [TestCase("--outline --around Run")]
    [TestCase("Read --around")]
    [TestCase("Read Other --around Run")]
    [TestCase("Read --around Run Other")]
    public async Task InspectAround_RejectsMixedSelectorsAndMissingOrExtraValues(string arguments)
    {
        File.WriteAllText(Path.Combine(_directory, "A.cs"), Block);
        var output = await TestCli.Run(_directory, ["inspect", "A.cs", .. arguments.Split(' ')], 1);

        Assert.That(output, Does.Contain("[Method] --around Text"));
    }

    [TestCase("missing")]
    [TestCase("target")]
    [TestCase(" ")]
    [TestCase("Target\nRun")]
    public async Task InspectAround_RejectsMissingOrInvalidTextWithoutDumpingTheBody(string text)
    {
        File.WriteAllText(Path.Combine(_directory, "A.cs"), "class A { void Read() { Target(); } }");
        var error = await TestCli.Run(_directory, ["inspect", "A.cs", "Read", "--around", text], 1);

        Assert.That(error, Does.Contain("--around").And.Not.Contain("Target();"));
    }

    [TestCase("--before")]
    [TestCase("--after")]
    public async Task MoveMethod_PlacesNextToTheSelectedOverloadWithComments(string placement)
    {
        const string head = "class B\n{\n    void Save() {}\n";
        const string anchor = "    // Keep this with Save\n    void Save(int id) {} // end\n";
        const string tail = "    void Finish() {}\n}";
        const string moved = "    int Get() { return 1; }\n";
        var first = Path.Combine(_directory, "A.cs");
        var second = Path.Combine(_directory, "B.cs");
        File.WriteAllText(first, Block);
        File.WriteAllText(second, head + anchor + tail);

        await TestCli.Run(_directory, ["move-method", "A.cs", "Get", "B.cs", placement, "B.Save(int)", "--apply"], 0);

        var middle = placement == "--before" ? moved + anchor : anchor + moved;
        Assert.That(File.ReadAllText(second), Is.EqualTo(head + middle + tail));
        Assert.That(File.ReadAllText(first), Does.Not.Contain("Get"));
    }

    [TestCase("Save")]
    [TestCase("Missing")]
    [TestCase("Other.Save(int)")]
    public async Task MoveMethod_RejectsAmbiguousOrMissingPlacementBeforeWriting(string anchor)
    {
        const string target = "class B { void Save() {} void Save(int n) {} }";
        var first = Path.Combine(_directory, "A.cs");
        var second = Path.Combine(_directory, "B.cs");
        File.WriteAllText(first, Block);
        File.WriteAllText(second, target);

        await TestCli.Run(_directory, ["move-method", "A.cs", "Get", "B.cs", "--before", anchor, "--apply"], 1);

        Assert.That(File.ReadAllText(first), Is.EqualTo(Block));
        Assert.That(File.ReadAllText(second), Is.EqualTo(target));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task MoveMethod_MovesOnlyTheSelectedOverloadWithItsComments(string mode, bool apply)
    {
        const string first = "class A\n{\n    int Get() => 1;\n";
        const string method = "\n    // Retain this\n    public static int Get(int n)\n    {\n        return n;\n    } // end\n";
        const string target = "class B\r\n{\r\n}\r\n";
        var source = Path.Combine(_directory, "A.cs");
        var destination = Path.Combine(_directory, "B.cs");
        File.WriteAllText(source, first + method + "}\n");
        File.WriteAllText(destination, target, System.Text.Encoding.Unicode);

        var output = await TestCli.Run(_directory, ["move-method", "A.cs", "Get(int)", "B.cs", mode], 0);

        var expected = apply ? target.Replace("}", method.TrimStart('\n').ReplaceLineEndings("\r\n") + "}") : target;
        Assert.That(File.ReadAllText(source), Is.EqualTo(first + (apply ? string.Empty : method) + "}\n"));
        var encoding = System.Text.Encoding.Unicode;
        Assert.That(File.ReadAllBytes(destination), Is.EqualTo(encoding.GetPreamble().Concat(encoding.GetBytes(expected))));
        Assert.That(output.Contains("Verified 2 written files"), Is.EqualTo(apply));
    }

    [TestCase(Overloads, "Get", "class B {}")]
    [TestCase(Block, "Get", "class B { int Get() => 2; }")]
    [TestCase(Block, "Get", "static class B {}")]
    [TestCase(Block, "Get", "class B {")]
    [TestCase("class A { string Get() => @\"a\nb\"; }", "Get", "class B {}")]
    public async Task MoveMethod_InvalidMoveLeavesBothFilesUntouched(string source, string name, string target)
    {
        var first = Path.Combine(_directory, "A.cs");
        var second = Path.Combine(_directory, "B.cs");
        File.WriteAllText(first, source);
        File.WriteAllText(second, target);

        await TestCli.Run(_directory, ["move-method", "A.cs", name, "B.cs", "--apply"], 1);

        Assert.That(File.ReadAllText(first), Is.EqualTo(source));
        Assert.That(File.ReadAllText(second), Is.EqualTo(target));
    }

    [Test]
    [Platform("Win")]
    public async Task MoveMethod_DestinationWriteFailureKeepsOriginalMethod()
    {
        var first = Path.Combine(_directory, "A.cs");
        var second = Path.Combine(_directory, "B.cs");
        File.WriteAllText(first, Block);
        File.WriteAllText(second, "class B {}");
        using var locked = File.OpenRead(second);

        await TestCli.Run(_directory, ["move-method", "A.cs", "Get", "B.cs", "--apply"], 1);

        Assert.That(File.ReadAllText(first), Is.EqualTo(Block));
        Assert.That(File.ReadAllText(second), Is.EqualTo("class B {}"));
    }

    [TestCase("public int Get() { return 1; }")]
    [TestCase("public int Get() => 1;")]
    public async Task Inspect_PrintsOnlyTheMethodAndLeavesSourceUnchanged(string method)
    {
        var source = $"class A {{ int Other() => Get(); {method} }}";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "Get"], 0);

        Assert.That(output.Trim(), Is.EqualTo(method));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("--constructor", "A(int)", "public A(int value) { _id = value; }")]
    [TestCase("--constructor", "A()", "public A() : this(1) { }")]
    [TestCase("--field", "A._id", "private readonly int _id = 42;")]
    [TestCase("--field", "_name", "string _name = \"_id\";")]
    public async Task Inspect_SelectsOnlyTheRequestedDeclaration(string option, string name, string expected)
    {
        const string source = "class A { private readonly int _id = 42; string _name = \"_id\"; static A() {} "
            + "public A() : this(1) { } public A(int value) { _id = value; } } class B { int _id; void A(int value) {} }";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", option, name], 0);

        Assert.That(output.Trim(), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("--constructor", "A", "ambiguous")]
    [TestCase("--constructor", "A(string)", "not found")]
    [TestCase("--field", "_id", "ambiguous")]
    [TestCase("--field", "A._Id", "not found")]
    [TestCase("--field", "_other", "--around")]
    public async Task Inspect_RefusesUncertainMembersWithoutPrintingSource(string option, string name, string error)
    {
        const string source = "class A { int _id = 42; A() {} A(int value) {} } class B { int _id; int _other, extra; }";
        File.WriteAllText(Path.Combine(_directory, "A.cs"), source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", option, name], 1);

        Assert.That(output, Does.Contain(error).And.Not.Contain("= 42"));
    }

    [Test]
    public async Task Inspect_OffersANarrowerReadForAnOversizedField()
    {
        var value = new string('x', 4096);
        File.WriteAllText(Path.Combine(_directory, "A.cs"), $"class A {{ string data = \"{value}\"; }}");

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "--field", "data"], 1);

        Assert.That(output, Does.Contain("--around").And.Not.Contain(value));
    }

    [TestCase("GetCellWidth")]
    [TestCase("Other")]
    public async Task Inspect_PrintsOriginalMethodWithDirectivesInsideOrElsewhere(string name)
    {
        const string method = "public int GetCellWidth() => 1;";
        const string other = "int Other() {\n#if LEGACY\nreturn 2;\n#else\nreturn 3;\n#endif\n}";
        var source = $"#nullable enable\nclass A {{ {method} {other} }}";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", name], 0);

        var expected = name == "GetCellWidth" ? method : other;
        Assert.That(output.Trim(), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("", 5, 2)]
    [TestCase("#define DEBUG\n", 4, 1)]
    public async Task Inspect_UsesFileSymbolsForOutlineAndMethod(string prefix, int line, int expected)
    {
        var source = prefix + Conditional;
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "--outline", "Get"], 0);

        Assert.That(output, Does.Contain($"{line} int Get()"));
        Assert.That(output.Trim(), Does.EndWith($"int Get() => {expected};"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Inspect_ExplainsWhyAnInactiveMethodIsMissing()
    {
        const string source = "class A {\n#if DEBUG\nint Get() => 1;\n#endif\n}";
        File.WriteAllText(Path.Combine(_directory, "A.cs"), source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", "Get"], 1);

        Assert.That(output, Does.Contain("inactive branches"));
    }

    [TestCase("--preview", false, false)]
    [TestCase("--apply", true, false)]
    [TestCase("--apply", true, true)]
    public async Task ScopedEdits_KeepSurroundingDirectives(string mode, bool apply, bool project)
    {
        const string source = "#nullable enable\nclass A\n{\n#region Values\n#pragma warning disable CS0168\n" +
            "    int Get() => 25;\n    int Other()\n    {\n        return 25;\n    }\n#pragma warning restore CS0168\n#endregion\n}";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        if (project)
        {
            File.WriteAllText(Path.Combine(_directory, "Demo.csproj"), "<Project/>");
        }

        await TestCli.Run(_directory, ["edit", "A.cs", "--body", "Other", "return 42;",
            "--in", "Get", "--replace", "25", "30", mode], 0);

        var expected = source.Replace("=> 25", "=> 30").Replace("return 25;", "return 42;");
        Assert.That(File.ReadAllText(path), Is.EqualTo(apply ? expected : source));
    }

    [Test]
    public async Task Extract_ExplainsWhyItCannotMoveCodePastDirectives()
    {
        const string source = "#nullable enable\nclass A { int Get(int input) => input + 25; }";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Get", "--extract", "Scale", "--apply"], 1);

        Assert.That(error, Does.Contain("preprocessor directives"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Scope_PreservesDirectivesInsideTheMethod()
    {
        const string source = "class A { int Get() {\n#region Limit 25\nreturn 25;\n#endregion\n} }";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Get", "--replace", "25", "30", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("return 25", "return 30")));
    }

    [TestCase("--body", "Get", "return 30;")]
    [TestCase("--in", "Get", "--replace", "return 25;", "#nullable disable\nreturn 30;")]
    [TestCase("--in", "Get", "--between", "int limit = 25;", "return limit;", "\n")]
    public async Task ScopedEdits_RejectDirectiveChanges(params string[] changes)
    {
        const string source = "class A { int Get() {\nint limit = 25;\n#region Value\nreturn 25;\n#endregion\nreturn limit;\n} }";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", .. changes, "--apply"], 1);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task ScopedEdits_StillRejectConditionalDirectives(string mode)
    {
        const string source = Conditional;
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Get", "--replace", "2", "3", mode], 1);

        Assert.That(output, Does.Contain("preprocessor directives"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase(Overloads, "Missing")]
    [TestCase(Overloads, "Get")]
    [TestCase("class A {\n#if DEBUG\nint Get() => 1;\n}", "Get")]
    public async Task Inspect_RequiresValidSyntaxAndOneMatchingDeclaration(string source, string name)
    {
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["inspect", "A.cs", name], 1);

        Assert.That(output, Is.Not.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Body_PreservesDeclarationsCommentsAndSourceLineEndings(string mode, bool apply)
    {
        const string source = "class A\r\n{\r\n    // Keep Get\r\n    public int Get(int value)\r\n    {\r\n" +
            "        return value;\r\n    }\r\n    int Upper(int value) => value; // Keep this too\r\n}";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory,
            ["edit", "A.cs", "--body", "Get", "value++;\n\nreturn value + 1;", "--body", "Upper", "value + 2", mode], 0);

        var expected = source.Replace("return value;", "value++;\r\n\r\n        return value + 1;")
            .Replace("=> value;", "=> value + 2;");
        Assert.That(File.ReadAllText(path), Is.EqualTo(apply ? expected : source));
        Assert.That(output, Does.Contain(apply ? "Verified" : "Would change"));
    }

    [Test]
    public async Task Inspect_RejectsInvalidUtf8EvenWithAPreamble()
    {
        var source = System.Text.Encoding.UTF8.GetBytes("class A { int Get() => 1; } //");
        byte[] bytes = [0xef, 0xbb, 0xbf, .. source, 0xff];
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllBytes(path, bytes);

        await TestCli.Run(_directory, ["inspect", "A.cs", "Get"], 1);

        Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
    }

    [TestCase("A.cs", Block, "Get", "   ")]
    [TestCase("A.cs", Block, "Get", "{ return 2; }")]
    [TestCase("A.cs", "class A { string Get() { return null; } }", "Get", "return @\"one\ntwo\";")]
    [TestCase("A.cs", "class A { string Get() { return null; } }", "Get", "return $@\"one\ntwo\";")]
    [TestCase("A.cs", "class A { int Get() => 1 /* note */; }", "Get", "2 /*")]
    [TestCase("A.cs", Block, "Missing", "return 2;")]
    [TestCase("A.cs", Overloads, "Get", "2")]
    [TestCase("A.cs", "interface I { int Get(); }", "Get", "return 2;")]
    [TestCase("A.cs", Block, "Get", "return +;")]
    [TestCase("A.cs", Block, "Get", "return 2; } int Extra() { return 3;")]
    [TestCase("A.cs", "class A { int Get() => 1; }", "Get", "2; int Extra() => 3")]
    [TestCase("A.vb", "Class A\n    Sub GetValue()\n    End Function\nEnd Class", "GetValue", "Return")]
    public async Task Body_InvalidLaterGroupPreventsEveryWrite(string file, string source, string name, string body)
    {
        var first = Path.Combine(_directory, "First.cs");
        var second = Path.Combine(_directory, file);
        File.WriteAllText(first, Block);
        File.WriteAllText(second, source);

        var output = await TestCli.Run(_directory,
            ["edit", "First.cs", "--replace", "return 1;", "return 2;", "--next", file, "--body", name, body, "--apply"], 1);

        Assert.That(output, Is.Not.Empty.And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(first), Is.EqualTo(Block));
        Assert.That(File.ReadAllText(second), Is.EqualTo(source));
    }

    [TestCase("A.cs", Overloads, "Get(Integer)", "A.Get(int)")]
    [TestCase("A.vb", "Class A\nSub GetValue(id As Integer, n As Integer)\nRun()\nEnd Sub\nEnd Class", "GetValue(int,int)", "GetValue(Integer, Integer)")]
    public async Task WrongSignature_OffersDeclaredSelectorsWithoutGuessing(string file, string source, string wrong, string suggestion)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        var inspection = await TestCli.Run(_directory, ["inspect", file, wrong, "--around", "Run"], 1);
        var edit = await TestCli.Run(_directory, ["edit", file, "--body", wrong, "Run()", "--apply"], 1);

        Assert.That(inspection, Does.Contain(suggestion).IgnoreCase.And.Not.Contain("Run()"));
        Assert.That(edit, Does.Contain(suggestion).IgnoreCase);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task AmbiguousSelector_ShowsOnlyTheFirstTwoVbChoices()
    {
        const string source = "Class A\nSub Read()\nEnd Sub\nSub Read(n As Integer)\nEnd Sub\nSub Read(s As String)\nEnd Sub\nEnd Class";
        File.WriteAllText(Path.Combine(_directory, "A.vb"), source);

        var output = await TestCli.Run(_directory, ["inspect", "A.vb", "Read"], 1);

        Assert.That(output, Does.Contain("Read()").IgnoreCase.And.Contain("Read(Integer)").IgnoreCase.And.Not.Contain("STRING"));
    }

    [Test]
    public async Task MissingAnchor_ConfirmsTheSelectedMethodRangeWithoutPrintingSource()
    {
        File.WriteAllText(Path.Combine(_directory, "A.cs"), "class A\n{\n    void Read() {\n        Run();\n    }\n}");

        var error = await TestCli.Run(_directory, ["inspect", "A.cs", "--in", "Read", "--around", "total"], 1);

        Assert.That(error, Does.Contain("L3-5").And.Contain("omit --around").And.Not.Contain("Run();"));
    }

    [TestCase("Program.cs", "var app = builder.Build();")]
    [TestCase("Options.vb", "Public Property Title As String")]
    public async Task InspectAround_FindsFileTextWithoutAMethod(string file, string target)
    {
        var lines = Enumerable.Range(1, 11).Select(number => number == 6 ? target : $"Line {number}");
        File.WriteAllText(Path.Combine(_directory, file), string.Join("\r\n", lines));

        var output = await TestCli.Run(_directory, ["inspect", file, "--around", target], 0);

        Assert.That(output.ReplaceLineEndings("\n").TrimEnd(), Is.EqualTo(
            $"L2-10\nLine 2\nLine 3\nLine 4\nLine 5\n{target}\nLine 7\nLine 8\nLine 9\nLine 10"));
    }

    [Test]
    public async Task Inspect_ShowsOneRangeForTopLevelStatementsAlongsideTypes()
    {
        const string source = "using System;\nConsole.WriteLine(1);\n\nConsole.WriteLine(2);\nclass Options {}";
        File.WriteAllText(Path.Combine(_directory, "Program.cs"), source);

        var output = await TestCli.Run(_directory, ["inspect", "Program.cs"], 0);

        Assert.That(output.ReplaceLineEndings("\n").TrimEnd(), Is.EqualTo("2-4 top-level statements\n5 class Options"));
    }

    [Test]
    public async Task InspectAround_MissingFileTextDoesNotPrintSourceOrSuggestAMethod()
    {
        File.WriteAllText(Path.Combine(_directory, "Program.cs"), "Run();");

        var error = await TestCli.Run(_directory, ["inspect", "Program.cs", "--around", "Missing"], 1);

        Assert.That(error, Does.Contain("No exact match").And.Not.Contain("Run();").And.Not.Contain("Method found"));
    }
}
