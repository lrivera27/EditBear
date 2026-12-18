using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class EditSourceCliTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-edit-").FullName;
        Directory.CreateDirectory(Path.Combine(_directory, "Orders"));
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public async Task ReadOnlyTarget_StopsTheWholeEdit()
    {
        const string original = "class Pending {}";
        var first = Path.Combine(_directory, "A.cs");
        var second = Path.Combine(_directory, "B.cs");
        File.WriteAllText(first, original);
        File.WriteAllText(second, original);
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            var error = await TestCli.Run(_directory, ["edit", "A.cs", "B.cs", "--replace", "Pending", "Done", "--apply"], 1);

            Assert.That(error, Does.Contain("writable").And.Contain("B.cs"));
            Assert.That(File.ReadAllText(first), Is.EqualTo(original));
            Assert.That(File.ReadAllText(second), Is.EqualTo(original));
        }
        finally
        {
            File.SetAttributes(second, FileAttributes.Normal);
        }
    }

    [TestCase("A.cs", "class A {\n    void Work() {\n        // Run\n        Run();\n        Run();\n    }\n}", "4:9, 5:9")]
    [TestCase("B.vb", "Class B\r\n    Sub Work()\r\n        Dim label = \"Run\"\r\n        Run()\r\n        Run()\r\n    End Sub\r\nEnd Class", "4:9, 5:9")]
    [TestCase("A.cs", "class A { void Work() { Run(); Run(); } }", "1:25, 1:32")]
    public async Task ScopedAmbiguity_ReportsOnlyEditablePositions(string file, string source, string positions)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", file, "--in", "Work", "--replace", "Run", "Log", "--apply"], 1);

        Assert.That(error, Does.Contain(positions).And.Contain("in the replacement").And.Not.Contain("label"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("--replace", "in the replacement", "Run(2)", "Done(2)", "  Run(1)\n  Done(2)")]
    [TestCase("--before", "following text", "Run(2)", "Done", "  Run(1)\n  Done\n  Run(2)")]
    [TestCase("--after", "preceding text", "  Run(1)\n  Run", "Done", "  Run(1)\n  Run(2)\n  Done")]
    public async Task AmbiguousAnchor_ReportsPositionsAndHowToNarrowTheMatch(
        string operation,
        string hint,
        string anchor,
        string replacement,
        string expected)
    {
        const string source = "  Run(1)\n  Run(2)";
        var path = Path.Combine(_directory, "A.vb");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", "A.vb", operation, "Run", "Done", "--preview"], 1);

        Assert.That(error, Does.Contain("1:3, 2:3").And.Contain(hint).And.Not.Contain("Run(1)"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["edit", "A.vb", operation, anchor, replacement, "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("<", ">2", "1:3, 2:3", "preceding text")]
    [TestCase("2<", ">", "1:7, 2:7", "following text")]
    public async Task Between_AmbiguousAnchorSuggestsExtendingAwayFromTheEdit(
        string start,
        string end,
        string positions,
        string hint)
    {
        const string source = "A1<old>1B\nA2<old>2B";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", path, "--between", start, end, "new", "--apply"], 1);

        Assert.That(error, Does.Contain(positions).And.Contain(hint));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["edit", path, "--between", "2<", ">2", "new", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo("A1<old>1B\nA2<new>2B"));
    }

    [Test]
    public async Task ExcessMatches_ReportTheConflictingPairAfterPriorEdits()
    {
        const string source = "class A {\n    void Run() {\n        Go();\n        Go();\n        Go();\n    }\n}";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", "A.cs", "--before", "void Run", "// Note",
            "--in", "Run", "--replace=2", "Go", "Log", "--apply"], 1);

        Assert.That(error, Does.Contain("more than 2 matches at 5:9, 6:9").And.Contain("in the replacement"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("--preview", false, "utf-16")]
    [TestCase("--apply", true, "utf-16")]
    [TestCase("--apply", true, "utf-16BE")]
    [TestCase("--apply", true, "utf-32")]
    [TestCase("--apply", true, "utf-32BE")]
    public async Task Edit_WithMixedLanguages_PreservesEncodingAndAppliesChangesInOrder(
        string mode,
        bool writes,
        string encodingName)
    {
        const string csharp = "class A\n{\n    string Name = \"old\";\n}\n";
        const string vb = "Class B\r\n\tDim Name As String = \"old\"\r\nEnd Class";
        var csPath = Path.Combine(_directory, "A.cs");
        var vbPath = Path.Combine(_directory, "B.vb");
        var encoding = System.Text.Encoding.GetEncoding(encodingName);
        File.WriteAllText(csPath, csharp);
        File.WriteAllText(vbPath, vb, encoding);

        var output = await TestCli.Run(_directory,
            ["edit", "A.cs", "B.vb", "--replace", "old", "new", "--replace", "\"new\"", "\"Café\"", mode], 0);

        var label = writes ? "Changed" : "Would change";
        var verification = writes ? "Verified 2 written files against the plan.\n" : string.Empty;
        Assert.That(output.ReplaceLineEndings("\n"), Is.EqualTo($"{label} A.cs\n{label} B.vb\n{verification}"));
        var expectedCs = writes ? csharp.Replace("old", "Café") : csharp;
        var expectedVb = writes ? vb.Replace("old", "Café") : vb;
        Assert.That(File.ReadAllBytes(csPath), Is.EqualTo(System.Text.Encoding.UTF8.GetBytes(expectedCs)));
        Assert.That(File.ReadAllBytes(vbPath), Is.EqualTo(encoding.GetPreamble().Concat(encoding.GetBytes(expectedVb))));
    }

    [TestCase("Notes?.vb", 0, "Changed Notes1.vb")]
    [TestCase("Missing*.vb", 1, "No files matched")]
    [TestCase("Order*.cs", 1, "affected by multiple steps")]
    public async Task Edit_ExpandsOnlyMatchingFilenamesAndChecksAllPaths(string pattern, int exitCode, string diagnostic)
    {
        const string original = "Const Count = 25";
        var files = new List<string> { "Orders.cs", "Notes1.vb", "Notes2.vb", "Notes10.vb", "Orders/Notes3.vb" };
        foreach (var file in files)
        {
            File.WriteAllText(Path.Combine(_directory, file), original);
        }

        var output = await TestCli.Run(_directory, ["edit", "Orders.cs", pattern, "--replace", "25", "80", "--apply"], exitCode);

        Assert.That(output, Does.Contain(diagnostic));
        foreach (var file in files)
        {
            var changed = exitCode == 0 && file is "Orders.cs" or "Notes1.vb" or "Notes2.vb";
            var expected = changed ? "Const Count = 80" : original;
            Assert.That(File.ReadAllText(Path.Combine(_directory, file)), Is.EqualTo(expected), file);
        }
    }

    [TestCase("if (ready)\n{\n    Run();\n}\n\nFinish();")]
    [TestCase("if (ready)\n        {\n            Run();\n        }\n\n        Finish();")]
    [TestCase("        if (ready)\n        {\n            Run();\n        }\n\n        Finish();")]
    public async Task Replace_IndentsRelativeLinesOnceAtTheAnchor(string replacement)
    {
        const string source = "class A\r\n{\r\n    void Work()\r\n    {\r\n        Run();\r\n    }\r\n}";
        const string expected = "if (ready)\r\n        {\r\n            Run();\r\n        }\r\n\r\n        Finish();";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", path, "--in", "Work", "--replace", "Run();", replacement, "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("Run();", expected)));
    }

    [Test]
    public async Task Replace_UsesEachVisualBasicMatchIndentation()
    {
        const string head = "Class A\n\tSub Work()\n";
        const string tail = "\tEnd Sub\nEnd Class";
        const string body = "\t\tRun()\n\t\tIf ready Then\n\t\t\tRun()\n\t\tEnd If\n";
        const string expected = "\t\tLog()\n\t\tRun()\n\t\tIf ready Then\n\t\t\tLog()\n\t\t\tRun()\n\t\tEnd If\n";
        var path = Path.Combine(_directory, "A.vb");
        File.WriteAllText(path, head + body + tail);

        await TestCli.Run(_directory, ["edit", path, "--in", "Work", "--replace=2", "Run()", "Log()\nRun()", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(head + expected + tail));
    }

    [TestCase(false, "Run();", "Start();\nFinish();")]
    [TestCase(true, "Run();", "Log(@\"a\nb\");")]
    [TestCase(true, "Run();", "Log(\"\"\"\na\n\"\"\");")]
    [TestCase(true, "Run();", "Log($@\"a\n{b}\");")]
    [TestCase(true, "Run", "Log\n")]
    [TestCase(true, "();", "();\nFinish();")]
    public async Task Replace_PreservesLiteralTextOutsideRelativeBlocks(
        bool scoped,
        string find,
        string replacement)
    {
        const string source = "class A\n{\n    void Work()\n    {\n        Run();\n    }\n}";
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        var command = new List<string> { "edit", path };
        if (scoped)
        {
            command.AddRange(["--in", "Work"]);
        }

        await TestCli.Run(_directory, [.. command, "--replace", find, replacement, "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace(find, replacement)));
    }

    [TestCase("--before", "    Log();\r\n    if (ready)\r\n        Run();")]
    [TestCase("--after", "    if (ready)\r\n        Run();\r\n        Log();")]
    public async Task Edit_InsertsBesideTheFirstOrLastMatchedLine(string operation, string expected)
    {
        var path = Path.Combine(_directory, "Work.cs");
        File.WriteAllText(path, "    if (ready)\r\n        Run();");

        await TestCli.Run(_directory, ["edit", path, operation, "ready)\n        Run", "Log();", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [Test]
    public async Task Edit_UsesSurroundingNewlinesForMatchingOnly()
    {
        var path = Path.Combine(_directory, "Work.vb");
        File.WriteAllText(path, "Sub Work()\n\tRun()\n\tFinish()\nEnd Sub");

        await TestCli.Run(_directory,
            ["edit", path, "--before", "\r\n\tRun()\r\n", "Start()", "--after", "\n\tRun()\n\t", "StopWork()", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo("Sub Work()\n\tStart()\n\tRun()\n\tStopWork()\n\tFinish()\nEnd Sub"));
    }

    [TestCase("A.cs", "Run();", "\n")]
    [TestCase("B.vb", "Run()", "\r\n")]
    public async Task Replace_BlankSearchSuggestsKeepingNearbyCode(string file, string call, string newline)
    {
        var path = Path.Combine(_directory, file);
        var source = call + newline + "    " + newline;
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", file, "--replace", "\n    \n", "\n\n", "--apply"], 1);

        Assert.That(error, Does.Contain("nearby code").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["edit", file, "--replace", call + "\n    \n", call + "\n\n", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(call + newline + newline));
    }

    [TestCase("--before")]
    [TestCase("--after")]
    public async Task Edit_RejectsRepeatedMultilineAnchors(string operation)
    {
        var path = Path.Combine(_directory, "Work.cs");
        const string source = "Run();\nLog();\nRun();\nLog();";
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory, ["edit", path, operation, "Run();\nLog();", "Extra();", "--apply"], 1);

        Assert.That(error, Does.Contain("matched more than once"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("A.cs", "--before", "", 0)]
    [TestCase("A.cs", "--before", "\n", 0)]
    [TestCase("A.cs", "--before", "\n\n", 1)]
    [TestCase("A.cs", "--after", "\r\n\r\n\r\n", 2)]
    [TestCase("A.vb", "--before", "\r\n\r\n", 1)]
    [TestCase("A.vb", "--after", "\n\t\n    ", 1)]
    public async Task Insert_PreservesExplicitBlankLinesAfterTheSnippet(
        string file,
        string operation,
        string ending,
        int blankLines)
    {
        var csharp = file.EndsWith(".cs");
        var source = csharp
            ? "class A\r\n{\r\n    void Work()\r\n    {\r\n        Start();\r\n        Finish();\r\n    }\r\n}"
            : "Class A\n\tSub Work()\n\t\tStart()\n\t\tFinish()\n\tEnd Sub\nEnd Class";
        var indent = csharp ? "        " : "\t\t";
        var call = csharp ? "Log();" : "Log()";
        var anchor = operation == "--after" ? "Start()" : "Finish()";
        var newline = csharp ? "\r\n" : "\n";
        var block = indent + call + string.Concat(Enumerable.Repeat(newline, blankLines + 1));
        var expected = source.Replace(indent + "Finish()", block + indent + "Finish()");
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", file, "--in", "Work", operation, anchor, "\n    " + call + ending, "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("\n", true)]
    [TestCase("\n", false)]
    [TestCase("\r\n", true)]
    [TestCase("\r\n", false)]
    public async Task After_UsesTheLastLineOfACheckedMultilineAnchorOnCrLf(string newline, bool scoped)
    {
        const string source = "class Work\r\n{\r\n    int Read(int n)\r\n    {\r\n        var total = n +\r\n            1;\r\n        return total;\r\n    }\r\n}\r\n";
        var file = Path.Combine(_directory, "Work.cs");
        File.WriteAllText(file, source);
        var anchor = "var total = n +" + newline + "            1;";
        var args = new List<string> { "edit", "--check", file };
        if (scoped)
        {
            args.AddRange(["--in", "Read"]);
        }

        await TestCli.Run(_directory, [.. args, "--after", anchor, "total += 2;", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Is.EqualTo(source.Replace("1;\r\n", "1;\r\n            total += 2;\r\n")));
    }

    [Test]
    public async Task Before_LeavesTripleSlashXmlDocumentationIntact()
    {
        const string source = "class Work\r\n{\r\n    /// <param name=\"n\">Input</param>\r\n    int Read(int n) => n;\r\n}";
        const string summary = "/// <summary>Read a number.</summary>";
        var file = Path.Combine(_directory, "Work.cs");
        File.WriteAllText(file, source);

        await TestCli.Run(_directory, ["edit", "--check", file, "--before", "/// <param", summary, "--apply"], 0);

        Assert.That(File.ReadAllText(file), Is.EqualTo(source.Replace("/// <param", summary + "\r\n    /// <param")));
    }

    [TestCase("--before", "Run();")]
    [TestCase("--after", "Run();")]
    [TestCase("--body", "Work")]
    public async Task Edit_IndentsPastedSnippetOnceAndKeepsInteriorBlankLines(string operation, string target)
    {
        const string source = "class A\r\n{\r\n    void Work()\r\n    {\r\n        Run();\r\n    }\r\n}";
        const string snippet = "\n        if (ready)\n        {\n            Log();\n        }\n\n        Finish();\n    ";
        const string block = "        if (ready)\r\n        {\r\n            Log();\r\n        }\r\n\r\n        Finish();";
        var expected = operation switch
        {
            "--before" => block + "\r\n        Run();",
            "--after" => "        Run();\r\n" + block,
            _ => block,
        };
        var path = Path.Combine(_directory, "A.cs");
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", path, operation, target, snippet, "--preview"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["edit", path, operation, target, snippet, "--apply"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("        Run();", expected)));
    }

    [Test]
    public async Task Edit_RebasesTabIndentedSnippetsAtTheSelectedVisualBasicLines()
    {
        const string source = "Class A\n\tSub Work()\n\t\tRun()\n\tEnd Sub\nEnd Class";
        const string body = "\tIf ready Then\r\n\t\tRun()\r\n\tEnd If";
        const string before = "\r\n\t\t\tLog()\r\n\r\n\t\t\tStart()\r\n";
        const string expected = "Class A\n\tSub Work()\n\t\tIf ready Then\n\t\t\tLog()\n\n\t\t\tStart()\n"
            + "\t\t\tRun()\n\t\tEnd If\n\tEnd Sub\nEnd Class";
        var path = Path.Combine(_directory, "A.vb");
        File.WriteAllText(path, source);

        await TestCli.Run(_directory,
            ["edit", path, "--body", "Work", body, "--in", "Work", "--before", "Run()", before, "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("A.cs", "--before", "var s = @\"a\nb\";")]
    [TestCase("A.cs", "--after", "var s = \"\"\"\na\n\"\"\";")]
    [TestCase("A.cs", "--before", "var s = $@\"a\n{1}\";")]
    [TestCase("A.cs", "--before", "#if DEBUG\nvar s = @\"a\nb\";\n#endif")]
    [TestCase("A.vb", "--after", "Dim x = <doc>\n    <child/>\n</doc>")]
    [TestCase("A.vb", "--after", "Dim s = \"a\nb\"")]
    [TestCase("A.vb", "--before", "Dim s = <doc>a\nb</doc>")]
    public async Task Edit_RejectsMultilineLiteralSnippetsBeforeWritingAnyFile(string file, string operation, string snippet)
    {
        var first = Path.Combine(_directory, "First.cs");
        var second = Path.Combine(_directory, file);
        const string original = "class First {}";
        var source = file == "A.cs" ? "class A\n{\n    void Work()\n    {\n        Run();\n    }\n}"
            : "Class A\n    Sub Work()\n        Run()\n    End Sub\nEnd Class";
        File.WriteAllText(first, original);
        File.WriteAllText(second, source);

        var error = await TestCli.Run(_directory,
            ["--summary", "edit", first, "--replace", "First", "Changed", "--next", second, operation, "Run()", snippet, "--apply"], 1);

        Assert.That(error, Does.Contain("--replace").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(first), Is.EqualTo(original));
        Assert.That(File.ReadAllText(second), Is.EqualTo(source));
    }

    [TestCase("--before", "    A()\r\n    B()\r\n    Call Run()")]
    [TestCase("--after", "    Call Run()\r\n    A()\r\n    B()")]
    public async Task Edit_InsertsIndentedLinesAndPreservesMissingFinalNewline(string operation, string expected)
    {
        var path = Path.Combine(_directory, "Sample.vb");
        File.WriteAllText(path, "Sub Work()\r\n    Call Run()");

        await TestCli.Run(_directory, ["edit", path, operation, "Run", "A()\nB()", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo("Sub Work()\r\n" + expected));
    }

    [TestCase("\n")]
    [TestCase("\r\n")]
    [TestCase("\r")]
    [TestCase("\u0085")]
    [TestCase("\u2028")]
    [TestCase("\u2029")]
    public async Task Edit_InsertsFieldsInsideTheClassUsingTheSourceLineBreak(string newline)
    {
        var path = Path.Combine(_directory, "Example.cs");
        var source = "class Example\n{\n    public int Num;\n}";
        File.WriteAllText(path, source.Replace("\n", newline));

        await TestCli.Run(_directory,
            ["edit", path, "--before", "int Num", "public int Id;",
                "--after", "int Num", "public int Age;\npublic int Size;", "--apply"], 0);

        var expected = "class Example\n{\n    public int Id;\n    public int Num;\n    public int Age;\n    public int Size;\n}";
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected.Replace("\n", newline)));
    }

    [TestCase("--replace=1,2", 0)]
    [TestCase("--replace=2,1", 1)]
    [TestCase("--replace=1,1", 1)]
    [TestCase("--replace=1,2,3", 1)]
    [TestCase("--replace=1,0", 1)]
    [TestCase("--replace=1,", 1)]
    public async Task CountedReplace_ChecksExactCountsInFileOrderBeforeWriting(string option, int status)
    {
        var first = Path.Combine(_directory, "Z.cs");
        var second = Path.Combine(_directory, "A.vb");
        File.WriteAllText(first, "old");
        File.WriteAllText(second, "old old");

        await TestCli.Run(_directory, ["edit", "Z.cs", "A.vb", option, "old", "new", "--apply"], status);

        Assert.That(File.ReadAllText(first), Is.EqualTo(status == 0 ? "new" : "old"));
        Assert.That(File.ReadAllText(second), Is.EqualTo(status == 0 ? "new new" : "old old"));
    }

    [TestCase("--preview", "Id Id", "Id Id")]
    [TestCase("--apply", "Id Id", "Id2 Id2")]
    [TestCase("--apply", "IdId", "Id2Id2")]
    public async Task CountedReplace_ExpandsOncePerOriginalMatchAcrossLanguages(
        string mode,
        string source,
        string expected)
    {
        var files = new List<string> { "Current.cs", "Legacy.vb" };
        foreach (var file in files)
        {
            File.WriteAllText(Path.Combine(_directory, file), source);
        }

        await TestCli.Run(_directory, ["edit", .. files, "--replace=2", "Id", "Id2", mode], 0);
        foreach (var file in files)
        {
            Assert.That(File.ReadAllText(Path.Combine(_directory, file)), Is.EqualTo(expected));
        }
    }

    [TestCase("aa", "--replace=2", "found 1")]
    [TestCase("aa aa aa", "--replace=2", "more than 2")]
    [TestCase("aaa", "--replace=2", "overlapping")]
    [TestCase("aa aa", "--replace=0", "positive count")]
    [TestCase("aa aa", "--replace=-2", "positive count")]
    [TestCase("aa aa", "--replace=2147483648", "positive count")]
    public async Task CountedReplace_RejectsUnsafeCountsBeforeWriting(string source, string option, string diagnostic)
    {
        var cs = Path.Combine(_directory, "A.cs");
        var vb = Path.Combine(_directory, "B.vb");
        File.WriteAllText(cs, "aa aa");
        File.WriteAllText(vb, source);

        var output = await TestCli.Run(_directory, ["edit", cs, vb, option, "aa", "x", "--apply"], 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(File.ReadAllText(cs), Is.EqualTo("aa aa"));
        Assert.That(File.ReadAllText(vb), Is.EqualTo(source));
    }

    [TestCase("--replace=2", 0, "new new")]
    [TestCase("--replace=0", 1, "old old")]
    [TestCase("--before=2", 1, "old old")]
    public async Task Count_PreviewAndApplyUseTheSameValidation(string operation, int exitCode, string expected)
    {
        var path = Path.Combine(_directory, "Item.vb");
        File.WriteAllText(path, "old old");

        await TestCli.Run(_directory, ["edit", "Item.vb", operation, "old", "new", "--preview"], exitCode);
        Assert.That(File.ReadAllText(path), Is.EqualTo("old old"));

        await TestCli.Run(_directory, ["edit", "Item.vb", operation, "old", "new", "--apply"], exitCode);
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Next_AppliesOnlyTheChangesForEachGroup(string mode, bool apply)
    {
        var first = Path.Combine(_directory, "First.cs");
        var second = Path.Combine(_directory, "Second.cs");
        var third = Path.Combine(_directory, "Legacy.vb");
        File.WriteAllText(first, "old old");
        File.WriteAllText(second, "old old");
        File.WriteAllText(third, "--next");
        File.WriteAllText(Path.Combine(_directory, "Extra.vb"), "start");

        var output = await TestCli.Run(_directory,
            ["edit", "*.cs", "--replace=2", "old", "new", "--after", "new new", "done",
                "--next", "Legacy.vb", "--replace", "--next", "ready",
                "--next", "Extra.vb", "--replace", "start", "--next", mode], 0);

        var expected = apply ? "new new\ndone" : "old old";
        Assert.That(File.ReadAllText(first), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(second), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(third), Is.EqualTo(apply ? "ready" : "--next"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Extra.vb")), Is.EqualTo(apply ? "--next" : "start"));
        var label = apply ? "Changed" : "Would change";
        var lines = $"{label} First.cs\n{label} Second.cs\n{label} Legacy.vb\n{label} Extra.vb\n";
        var verification = apply ? "Verified 4 written files against the plan.\n" : string.Empty;
        Assert.That(output.ReplaceLineEndings("\n"), Is.EqualTo(lines + verification));
    }

    [Test]
    public async Task Next_SplitValueIdentifiesTheChangeWithoutPrintingOperands()
    {
        var path = Path.Combine(_directory, "Data.vb");
        File.WriteAllText(path, "old");

        var command = new List<string>
        {
            "edit", "Data.vb", "--replace", "old", "first",
            "--next", "Data.vb", "--replace", "first", "second", "--replace", "second",
        };
        var error = await TestCli.Run(_directory, [.. command, "private", "value", "--apply"], 1);

        Assert.That(error, Does.Contain("change 2 in group 2").And.Contain("one argument"));
        Assert.That(error, Does.Not.Contain("private").And.Not.Contain("second").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("old"));

        await TestCli.Run(_directory, [.. command, "private value", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo("private value"));
    }

    [TestCase("Legacy.vb --replace missing new", "no exact match")]
    [TestCase("*.cs --replace old new", "no exact match")]
    [TestCase("Missing*.vb --replace old new", "No files matched")]
    [TestCase("", "path after --next")]
    [TestCase("--next Legacy.vb --replace old new", "path after --next")]
    [TestCase("--replace old new", "path after --next")]
    [TestCase("Legacy.vb --replace old", "--replace Old New")]
    [TestCase("Legacy.vb --between old end", "--between Left Right Text")]
    [TestCase("Legacy.vb", "Usage")]
    public async Task Next_InvalidGroupPreventsEveryWrite(string tail, string diagnostic)
    {
        var first = Path.Combine(_directory, "First.cs");
        var second = Path.Combine(_directory, "Legacy.vb");
        File.WriteAllText(first, "old");
        File.WriteAllText(second, "old");
        var group = tail.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

        var output = await TestCli.Run(_directory,
            ["edit", "First.cs", "--replace", "old", "new", "--next", .. group, "--apply"], 1);

        Assert.That(output, Does.Contain(diagnostic).And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("old"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("old"));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Between_PreservesAnchorsAndNormalizesOnlyNewText(string mode, bool apply)
    {
        const string first = "class A\n{\n    int Value = 1 + 2;\n}";
        const string second = "Class B\r\n\tDim Value = 4\r\n\tDim Old = 5\r\nEnd Class";
        var cs = Path.Combine(_directory, "A.cs");
        var vb = Path.Combine(_directory, "B.vb");
        File.WriteAllText(cs, first);
        File.WriteAllText(vb, second, System.Text.Encoding.Unicode);

        var output = await TestCli.Run(_directory,
            ["edit", "A.cs", "--replace", "Value", "Count", "--between", "Count = ", ";", "8",
                "--next", "B.vb", "--between", "Class B\n", "\nEnd Class", "\tDim X = 2\n\tDim Y = 3", mode], 0);

        var expectedCs = apply ? "class A\n{\n    int Count = 8;\n}" : first;
        var expectedVb = apply ? "Class B\r\n\tDim X = 2\r\n\tDim Y = 3\r\nEnd Class" : second;
        Assert.That(File.ReadAllText(cs), Is.EqualTo(expectedCs));
        Assert.That(File.ReadAllText(vb), Is.EqualTo(expectedVb));
        Assert.That(output, Does.Contain(apply ? "Verified 2 written files" : "Would change"));
    }

    [TestCase("a old b", "", "ab")]
    [TestCase("ab", "--next", "a--nextb")]
    public async Task Between_AllowsDeletionAndInsertion(string source, string text, string expected)
    {
        var path = Path.Combine(_directory, "Item.cs");
        File.WriteAllText(path, source);

        await TestCli.Run(_directory, ["edit", path, "--between", "a", "b", text, "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("a a b", "a", "b", "more than once")]
    [TestCase("a b b", "a", "b", "end anchor more than once")]
    [TestCase("a bbb", "a", "bb", "end anchor more than once")]
    [TestCase("a b", "x", "b", "no exact match")]
    [TestCase("a b", "a", "x", "no exact end")]
    [TestCase("a b", "a", " ", "nonblank end anchor. Use nearby code")]
    [TestCase("a b", " ", "b", "nonblank")]
    [TestCase("a b", "b", "a", "ordered")]
    [TestCase("abc", "ab", "bc", "overlapping")]
    [TestCase("a b", "a", "a", "overlapping")]
    public async Task Between_InvalidAnchorsPreventEveryWrite(string source, string start, string end, string diagnostic)
    {
        var first = Path.Combine(_directory, "A.cs");
        var second = Path.Combine(_directory, "B.vb");
        File.WriteAllText(first, "old");
        File.WriteAllText(second, source);

        var output = await TestCli.Run(_directory,
            ["edit", first, "--replace", "old", "new", "--next", second, "--between", start, end, "x", "--apply"], 1);

        Assert.That(output, Does.Contain(diagnostic).And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("old"));
        Assert.That(File.ReadAllText(second), Is.EqualTo(source));
    }

    [TestCase("Dim aaa = 0", "more than once")]
    [TestCase("Dim AA = 0", "no exact match")]
    [TestCase("Dim other = 0", "no exact match")]
    public async Task Edit_WhenLaterMatchIsUnsafe_LeavesBothFilesUntouched(string second, string error)
    {
        var cs = Path.Combine(_directory, "First.cs");
        var vb = Path.Combine(_directory, "Second.vb");
        const string first = "int aa = 0;";
        File.WriteAllText(cs, first);
        File.WriteAllText(vb, second);

        var output = await TestCli.Run(_directory, ["edit", cs, vb, "--replace", "aa", "bb", "--apply"], 1);

        Assert.That(output, Does.Contain(error));
        Assert.That(output, Does.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(cs), Is.EqualTo(first));
        Assert.That(File.ReadAllText(vb), Is.EqualTo(second));
    }

    [TestCase("old", "Would change A.cs")]
    [TestCase("missing", "no exact match")]
    public async Task EditWithoutMode_ValidatesReadOnlyAndFailsTheBuildGate(string anchor, string expected)
    {
        var path = Path.Combine(_directory, "A.cs");
        const string source = "class A { int old; }";
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["edit", "A.cs", "--replace", anchor, "value"], 1);

        Assert.That(output, Does.Contain(expected).And.Contain("--apply").And.Not.Contain("Verified").And.Not.Contain("Usage"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task EditWithoutMode_PreviewsEveryGroupWithoutWriting()
    {
        var path = Path.Combine(_directory, "A.cs");
        var other = Path.Combine(_directory, "B.vb");
        File.WriteAllText(path, "class A {}");
        File.WriteAllText(other, "Class B\nEnd Class");

        var output = await TestCli.Run(_directory,
            ["edit", "A.cs", "--replace", "A", "NewA", "--next", "B.vb", "--replace", "B", "NewB"], 1);

        Assert.That(output, Does.Contain("Would change A.cs").And.Contain("Would change B.vb"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("class A {}"));
        Assert.That(File.ReadAllText(other), Is.EqualTo("Class B\nEnd Class"));
    }
}
