using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.FindSymbol;

[TestFixture]
public class FindSymbolCliTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-find-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("find")]
    [TestCase("definitions")]
    [TestCase("references")]
    [TestCase("callers")]
    public async Task ExcludeTests_FiltersEachNameAndKeepsSharedProductionSources(string command)
    {
        const string source = "class A { void Load() { Save(); } void Save() { Load(); } }";
        File.WriteAllText(Path.Combine(_directory, "Contest.cs"), source);
        var expected = await TestCli.Run(_directory, [command, "Load", "--next", "Save"], 0);

        File.WriteAllText(Path.Combine(_directory, "App.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(_directory, "App.Tests.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(_directory, "StoreTest.cs"), source);
        File.WriteAllText(Path.Combine(_directory, "StoreTests.vb"),
            "Class B\nSub Load()\nSave()\nEnd Sub\nEnd Class");
        var tests = Directory.CreateDirectory(Path.Combine(_directory, "App.UnitTests"));
        File.WriteAllText(Path.Combine(tests.FullName, "Fixture.cs"), source);

        var all = await TestCli.Run(_directory, [command, "Load", "--next", "Save"], 0);
        var filtered = await TestCli.Run(_directory,
            [command, "Load", ".", "--exclude-tests", "--next", "Save"], 0);

        Assert.That(all, Does.Contain("Fixture.cs").And.Contain("StoreTests.vb"));
        Assert.That(filtered, Is.EqualTo(expected));
    }

    [TestCase("Tests", "App.csproj")]
    [TestCase("fixtures", "App.tests.vbproj")]
    public async Task ExcludeTests_SkipsTestInputsBeforeBinding(string folder, string project)
    {
        File.WriteAllText(Path.Combine(_directory, "App.cs"),
            "class A { void Load() {} void Run() { Load(); } }");
        var tests = Directory.CreateDirectory(Path.Combine(_directory, folder));
        File.WriteAllText(Path.Combine(tests.FullName, project), "<Project />");
        File.WriteAllText(Path.Combine(tests.FullName, "Broken.cs"), "class {");

        var output = await TestCli.Run(_directory, ["callers", "A.Load", "--exclude-tests"], 0);

        Assert.That(output, Does.Contain("A.Load bound references: 1"));
    }

    [TestCase("find", "Definition Ledger.cs:2", 2)]
    [TestCase("definitions", "Definition Ledger.cs:2", 1)]
    [TestCase("references", "Call Ledger.cs:2 in Read", 1)]
    [TestCase("callers", "Call Ledger.cs:2 in Read", 1)]
    public async Task Search_MatchesIdentifiersWithEmbeddedFormattingCharacters(
        string command,
        string firstHit,
        int count)
    {
        const string source = "// résumé\nclass Ledger { int Lo\u200Cad() => 1; int Read() => Lo\u200Cad(); }";
        File.WriteAllText(Path.Combine(_directory, "Ledger.cs"), source);

        var output = await TestCli.Run(_directory, [command, "Load"], 0);

        Assert.That(output, Does.StartWith(firstHit).And.Contain($"Load name candidates: {count}"));
    }

    [TestCase("find")]
    [TestCase("definitions")]
    [TestCase("references")]
    [TestCase("callers")]
    public async Task GroupedNames_MatchSeparateLookupsIncludingCaseAndRepeats(string command)
    {
        File.WriteAllText(Path.Combine(_directory, "A.cs"),
            @"class A { void Load() { \u0053ave(); } void Run() { Load(); } }");
        File.WriteAllText(Path.Combine(_directory, "B.vb"),
            "Class B\nSub Save()\n[LOAD]()\nEnd Sub\nEnd Class");

        var load = await TestCli.Run(_directory, [command, "Load"], 0);
        var lower = await TestCli.Run(_directory, [command, "load"], 0);
        var save = await TestCli.Run(_directory, [command, "Save"], 0);
        var grouped = await TestCli.Run(_directory,
            [command, "Load", ".", "--next", "load", "--next", "Save", "--next", "Load"], 0);

        Assert.That(grouped, Is.EqualTo(load + lower + save + load));
    }

    [TestCase("A.Load", 0)]
    [TestCase("A.Missing", 1)]
    public async Task GroupedNames_RespectInterveningQualifiedLookup(string qualified, int exitCode)
    {
        File.WriteAllText(Path.Combine(_directory, "A.cs"),
            "class A { void Load() {} void Run() { Load(); } }");

        var first = await TestCli.Run(_directory, ["references", "Run"], 0);
        var middle = await TestCli.Run(_directory, ["references", qualified], exitCode);
        var last = await TestCli.Run(_directory, ["references", "Load"], 0);
        var grouped = await TestCli.Run(_directory,
            ["references", "Run", "--next", qualified, "--next", "Load"], exitCode);

        Assert.That(grouped, Is.EqualTo(first + middle + (exitCode == 0 ? last : string.Empty)));
    }

    [TestCase("find", 2, 2, 1)]
    [TestCase("definitions", 2, 0, 0)]
    [TestCase("references", 0, 2, 1)]
    [TestCase("callers", 0, 2, 0)]
    public async Task Search_SeparatesDeclarationsInvocationsAndOtherUses(
        string command,
        int definitions,
        int calls,
        int uses)
    {
        const string source = """
            partial class Stock
            {
                int Limit() => 10;
                T Limit<T>(T value) => value;
                string Text = "Limit()"; // Limit()
                void Refresh(Stock item)
                {
                    var total = item?.Limit<int>(@Limit());
                    var label = nameof(Limit);
                    var unrelated = item.LimitOther() + limit();
                }
            }
            """;
        var path = Path.Combine(_directory, "Stock.cs");
        File.WriteAllText(path, source);

        var result = await TestCli.Run(_directory, [command, "Limit"], 0);
        var lines = result.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.That(lines.Count(line => line.TrimStart().StartsWith("Definition ")), Is.EqualTo(definitions));
        Assert.That(lines.Count(line => line.Contains("Stock.cs:")), Is.EqualTo(1));
        Assert.That(lines.Count(line => line.TrimStart().StartsWith("Call ") && line.Contains("8 in Refresh")), Is.EqualTo(calls));
        Assert.That(lines.Count(line => line.StartsWith("  Use ")), Is.EqualTo(uses));
        Assert.That(lines[^1], Is.EqualTo($"Limit name candidates: {definitions + calls + uses}"));
        Assert.That(lines, Has.Length.EqualTo(definitions + calls + uses + 1));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Definitions_LabelsTheFirstDeclarationAfterAnEarlierUseInEachFile()
    {
        const string cs = "class Order {\nvoid Run() { Save(); }\nvoid Save() {}\n}";
        const string vb = "Class Report\nSub Run()\nSave()\nEnd Sub\nSub SAVE()\nEnd Sub\nEnd Class";
        var src = Directory.CreateDirectory(Path.Combine(_directory, "Src")).FullName;
        File.WriteAllText(Path.Combine(src, "Order.cs"), cs);
        File.WriteAllText(Path.Combine(src, "Report.vb"), vb);
        File.WriteAllText(Path.Combine(_directory, "Other.cs"), cs);

        var output = await TestCli.Run(_directory, ["definitions", "Save", "Src"], 0);

        Assert.That(output.Replace('\\', '/').TrimEnd(), Is.EqualTo(string.Join(Environment.NewLine,
            "Definition Src/Order.cs:3", "Definition Src/Report.vb:5", "Save name candidates: 2")));
    }

    [Test]
    public async Task Search_MatchesBracketedAndMixedCaseVisualBasicWithoutCommentOrStringHits()
    {
        const string source = """
            Partial Class Report
                Public Sub [Render]()
                End Sub
                Sub Refresh()
                    Dim example = "a ""Render()"" example" ' Render()
                    REM Render()
                    Me.RENDER()
                    Call [Render]
                    Dim handler = AddressOf Render
                End Sub
            End Class
            """;
        File.WriteAllText(Path.Combine(_directory, "Report.vb"), source, Encoding.Unicode);

        var result = await TestCli.Run(_directory, ["find", "render", "Report.vb"], 0);

        Assert.That(result, Does.StartWith(string.Join(Environment.NewLine,
            "Definition Report.vb:2", "  Call 7 in Refresh", "  Call 8 in Refresh",
            "  Use 9 in Refresh", "render name candidates: 4")));
    }

    [Test]
    public async Task Search_RestrictsTraversalAndReportsRelativePathsInStableOrder()
    {
        foreach (var folder in new List<string> { "Other", "Src/Z", "Src/bin", "Src/OBJ", "Src/.git", "Src/.claude/worktrees/feature", "Src/A" })
        {
            var directory = Directory.CreateDirectory(Path.Combine(_directory, folder));
            File.WriteAllText(Path.Combine(directory.FullName, "Item.cs"), @"class \u0049tem { Item value; }");
        }

        var result = await TestCli.Run(_directory, ["find", "Item", "Src"], 0);

        Assert.That(result.Replace('\\', '/'), Does.StartWith(string.Join(Environment.NewLine,
            "Definition Src/A/Item.cs:1", "  Use 1", "Definition Src/Z/Item.cs:1", "  Use 1", "Item name candidates: 4")));
    }

    [TestCase("cs", "class A { void Run() { Load(25); } }", true)]
    [TestCase("vb", "    Call Load(25)", true)]
    [TestCase("cs", "class A { void Run() { Load(\"private\"); } }", false)]
    [TestCase("cs", "class A { void Run() { Load(25); } } // private", false)]
    [TestCase("vb", "    Call Load(25) ' private", false)]
    [TestCase("cs", "class A { void Run() { /* details\n private */ Load(25); } }", false)]
    public async Task Callers_ShowsShortLinesAndOmitsQuotedTextAndComments(
        string extension,
        string source,
        bool showLine)
    {
        var file = $"A.{extension}";
        File.WriteAllText(Path.Combine(_directory, file), source);

        var result = await TestCli.Run(_directory, ["callers", "Load"], 0);

        Assert.That(result, Does.StartWith($"Call {file}:"));
        Assert.That(result.Contains(source.Trim()), Is.EqualTo(showLine));
        Assert.That(result, Does.Not.Contain("private"));
    }

    [TestCase("Load", "name candidates")]
    [TestCase("A.Load", "bound references")]
    public async Task Callers_PrintsRepeatedSnippetOnceAndKeepsEveryLocation(string selector, string label)
    {
        const string source = """
            class A {
                void Load() {}
                void Run() {
                    Load(); Load();
                    Load(); Load();
                    Load();
                }
                void Other() {
                    Load();
                }
            }
            """;
        File.WriteAllText(Path.Combine(_directory, "A.cs"), source);

        var output = await TestCli.Run(_directory, ["callers", selector], 0);

        Assert.That(output.TrimEnd(), Is.EqualTo(string.Join(Environment.NewLine,
            "Call A.cs:4 in Run  Load(); Load();", "  Call 4 in Run", "  Call 5 in Run", "  Call 5 in Run",
            "  Call 6 in Run  Load();", "  Call 9 in Other  Load();", $"{selector} {label}: 6")));
    }

    [TestCase(100, true)]
    [TestCase(101, false)]
    public async Task Callers_LimitsSnippetsByOriginalLineLength(int length, bool showLine)
    {
        const string call = "class A { void Run() { Load(25); } }";
        File.WriteAllText(Path.Combine(_directory, "A.cs"), call.PadLeft(length));

        var output = await TestCli.Run(_directory, ["callers", "Load"], 0);

        Assert.That(output, Does.StartWith("Call A.cs:1"));
        Assert.That(output.Contains(call), Is.EqualTo(showLine));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Search_ReportsMatchesBeforeTheFirstUnreadableFileOnly(bool grouped)
    {
        File.WriteAllText(Path.Combine(_directory, "A.cs"), "class Widget { } class Other { }");
        File.WriteAllBytes(Path.Combine(_directory, "B.vb"), [0xff, 0x80]);
        File.WriteAllBytes(Path.Combine(_directory, "C.cs"), [0xff, 0x80]);
        File.WriteAllText(Path.Combine(_directory, "D.cs"), "class Widget { }");

        var arguments = new List<string> { "definitions", "Widget" };
        if (grouped)
        {
            arguments.AddRange(["--next", "Other"]);
        }

        var output = await TestCli.Run(_directory, arguments, 1);

        Assert.That(output.Split("Definition "), Has.Length.EqualTo(2));
        Assert.That(output, Does.Contain("Definition A.cs:1").And.Contain("Unsupported encoding").And.Contain("B.vb"));
        Assert.That(output, Does.Not.Contain("C.cs").And.Not.Contain("D.cs").And.Not.Contain("name candidates"));
    }

    [TestCase("_limit", 2)]
    [TestCase("limit", 3)]
    public async Task Search_SeparatesVisualBasicFieldsAndParametersFromUses(string name, int declarationLine)
    {
        const string source = """
            Class Report
                Private _count, _limit As Integer
                Sub Refresh(limit As Integer)
                    _limit = limit
                End Sub
            End Class
            """;
        File.WriteAllText(Path.Combine(_directory, "Report.vb"), source);

        var definitions = await TestCli.Run(_directory, ["definitions", name], 0);
        var references = await TestCli.Run(_directory, ["references", name], 0);

        Assert.That(definitions, Does.StartWith($"Definition Report.vb:{declarationLine}").And.Contain($"{name} name candidates: 1"));
        Assert.That(references, Does.StartWith("Use Report.vb:4 in Refresh").And.Contain($"{name} name candidates: 1"));
    }

    [Test]
    public async Task Callers_FindsVisualBasicInvocationsAndSkipsMultilineStringText()
    {
        const string source = """
            Class Report
                Function Total() As Integer
                    Return 1
                End Function
                Sub Refresh()
                    Call Me.Total
                    Dim sample = "first
                    Total()
                    last"
                    Dim label = $"Total {Total()}"
                End Sub
            End Class
            """;
        File.WriteAllText(Path.Combine(_directory, "Report.vb"), source);

        var output = await TestCli.Run(_directory, ["callers", "Total"], 0);

        Assert.That(output.TrimEnd(), Is.EqualTo(string.Join(Environment.NewLine,
            "Call Report.vb:6 in Refresh  Call Me.Total", "  Call 10 in Refresh", "Total name candidates: 2")));
    }

    [TestCase("find", "Store.Load", "find Load")]
    [TestCase("definitions", "Load(int)", "definitions Load")]
    [TestCase("references", "Load(int)", "Store.Load(int)")]
    [TestCase("callers", "Load(int)", "Store.Load(int)")]
    public async Task InvalidLookup_SuggestsTheExpectedSelector(string command, string invalid, string hint)
    {
        var error = await TestCli.Run(_directory, [command, "Read", "--next", invalid], 1);

        Assert.That(error, Does.Contain(hint).And.Not.Contain("name candidates"));
    }

    [Test]
    public async Task IncompleteGroup_RequestsAnotherSelector()
    {
        var error = await TestCli.Run(_directory, ["callers", "Read", "--next"], 1);

        Assert.That(error, Does.Contain("after --next").And.Not.Contain("name candidates"));
    }

    [TestCase("Missing", "NoSuchFolder")]
    [TestCase("A.B", ".")]
    [TestCase("Find", "bad.vb")]
    public async Task Search_ReportsInvalidRequestsAndUnreadableSource(string name, string path)
    {
        File.WriteAllBytes(Path.Combine(_directory, "bad.vb"), [0xFE, 0xFE]);

        var error = await TestCli.Run(_directory, ["find", name, path], 1);

        Assert.That(error, Is.Not.Empty.And.Not.Contain("Unhandled exception"));
    }
}
