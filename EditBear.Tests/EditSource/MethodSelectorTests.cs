using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class MethodSelectorTests
{
    private const string CSharp = """
        partial class Stock
        {
            int Load() => 25;
            int Load(int x) => x + 25;
            int Load(ref int x) => x + 25;
            int Load(int x, string key) => x + 25;
        }
        class Other { int Load(int x) => x + 25; }
        """;

    private const string VisualBasic = """
        Partial Public Class Stock
            Public Overloads Function Load() As Integer
                Return 25
            End Function
            Public Overloads Function Load(ByVal x As Integer) As Integer
                Return x + 25
            End Function
            Public Overloads Function Load(x As Integer, ByRef key As String) As Integer
                Return x + 25
            End Function
        End Class
        """;

    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-selector-").FullName;
        File.WriteAllText(Path.Combine(_directory, "Stock.cs"), CSharp);
        File.WriteAllText(Path.Combine(_directory, "Stock.vb"), VisualBasic);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("Stock.cs", "Stock.Load(int)", "int Load(int x) => x + 25;")]
    [TestCase("Stock.cs", "Load(ref int)", "int Load(ref int x) => x + 25;")]
    [TestCase("Stock.cs", "Load(int,string)", "int Load(int x, string key) => x + 25;")]
    [TestCase("Stock.vb", "stock.load(integer)", "Load(ByVal x As Integer)")]
    [TestCase("Stock.vb", "Load(Integer, ByRef String)", "Load(x As Integer, ByRef key As String)")]
    public async Task InspectAndScope_SelectTheSameOverload(string file, string selector, string signature)
    {
        var path = Path.Combine(_directory, file);
        var original = File.ReadAllText(path);
        var inspection = await TestCli.Run(_directory, ["inspect", file, selector], 0);
        Assert.That(inspection, Does.Contain(signature));
        Assert.That(inspection.Split("Load("), Has.Length.EqualTo(2));

        await TestCli.Run(_directory, ["edit", file, "--in", selector, "--replace", "25", "80", "--apply"], 0);

        var position = original.IndexOf("25", original.IndexOf(signature, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.That(File.ReadAllText(path), Is.EqualTo(original.Remove(position, 2).Insert(position, "80")));
    }

    [TestCase("Stock.cs", "Stock.Load", 4, "Load(ref int)", "int Load(int x, string key)")]
    [TestCase("Stock.vb", "stock.load", 3, "Load(INTEGER)", "Load(x As Integer, ByRef key As String)")]
    public async Task InspectOverloads_ShowsDeclarationsAndBodiesForTheRequestedType(
        string file,
        string name,
        int count,
        string signature,
        string body)
    {
        var path = Path.Combine(_directory, file);
        var before = File.ReadAllBytes(path);

        var output = await TestCli.Run(_directory, ["inspect", file, "--overloads", name], 0);

        Assert.That(output, Does.Contain("L2").Or.Contain("L3"));
        Assert.That(output, Does.Contain(signature).And.Contain(body).And.Not.Contain("Other."));
        Assert.That(output.Split("Stock.Load("), Has.Length.EqualTo(count + 1));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
    }

    [Test]
    public async Task InspectOverloads_AllowsOtherNamesAndFilesInTheSameRead()
    {
        var result = await TestCli.Run(_directory, ["inspect", "Stock.cs", "--overloads", "Load",
            "--next", "Stock.vb", "--overloads", "load", "--next", "Stock.cs", "Stock.Load()"], 0);

        Assert.That(result, Does.Contain("Stock.Load(int)").And.Contain("Other.Load(int)").And.Contain("Stock.Load(INTEGER)"));
        Assert.That(result.TrimEnd(), Does.EndWith("int Load() => 25;"));
    }

    [Test]
    public async Task InspectOverloads_ListsSelectorsWhenTheSetIsTooLong()
    {
        var body = new string('x', 5000);
        File.WriteAllText(Path.Combine(_directory, "Values.cs"), $"class Values {{ string Get() => \"{body}\"; string Get(int i) => i.ToString(); }}");

        var result = await TestCli.Run(_directory, ["inspect", "Values.cs", "--overloads", "Get"], 0);

        Assert.That(result, Does.Contain("Values.Get()").And.Contain("Values.Get(int)").And.Contain("signatures"));
        Assert.That(result, Does.Not.Contain("ToString").And.Not.Contain(body));
        Assert.That(result.Length, Is.LessThan(4200));
    }

    [TestCase("Missing")]
    [TestCase("Load(int)")]
    [TestCase("Lo*(string)")]
    [TestCase(" ")]
    public async Task InspectOverloads_RejectsMissingOrIncompatibleSelectors(string selector)
    {
        var error = await TestCli.Run(_directory, ["inspect", "Stock.cs", "--overloads", selector], 1);

        Assert.That(error, Does.Contain("--overloads").And.Not.Contain("25"));
    }

    [TestCase("Stock.cs", "Stock.Loa?", 4)]
    [TestCase("Stock.vb", "stock.lo*", 3)]
    public async Task InspectPattern_AcceptsWildcardsOnlyInTheMethodName(string file, string pattern, int count)
    {
        var path = Path.Combine(_directory, file);
        var before = File.ReadAllBytes(path);

        var result = await TestCli.Run(_directory, ["inspect", file, pattern], 0);
        var explicitGroup = await TestCli.Run(_directory, ["inspect", file, "--overloads", pattern], 0);

        Assert.That(result, Is.EqualTo(explicitGroup));
        Assert.That(result.Split("Stock.Load("), Has.Length.EqualTo(count + 1));
        Assert.That(result, Does.Contain("25").And.Not.Contain("Other.Load"));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
    }

    [Test]
    public async Task InspectPattern_GroupsDifferentNamesWithoutChangingExactSelection()
    {
        const string source = "class Travel {\nvoid GoFar() {}\nvoid Stop() {}\n#if OFF\nvoid GoHome() {}\n#endif\nvoid GoBack() {}\n}";
        File.WriteAllText(Path.Combine(_directory, "Travel.cs"), source);

        var output = await TestCli.Run(_directory, ["inspect", "Travel.cs", "Go*", "--next", "Stock.vb", "Load()"], 0);

        Assert.That(output, Does.Contain("L2 Travel.GoFar()").And.Contain("L7 Travel.GoBack()").And.Contain("Return 25"));
        Assert.That(output, Does.Not.Contain("GoHome").And.Not.Contain("Stop()"));
        Assert.That(output.IndexOf("GoFar", StringComparison.Ordinal), Is.LessThan(output.IndexOf("GoBack", StringComparison.Ordinal)));
    }

    [Test]
    public async Task InspectPattern_ListsAllSignaturesWhenTheMethodsWillNotFit()
    {
        var body = new string('x', 4100);
        var source = $"class Store {{ string ReadAll() => \"{body}\"; int ReadPage() => 1; }}";
        File.WriteAllText(Path.Combine(_directory, "Store.cs"), source);

        var output = await TestCli.Run(_directory, ["inspect", "Store.cs", "Read*"], 0);

        Assert.That(output, Does.Contain("signatures only").And.Contain("Store.ReadAll()").And.Contain("Store.ReadPage()"));
        Assert.That(output, Does.Not.Contain(body).And.Not.Contain("=>"));
    }

    [Test]
    public async Task InspectPattern_NullableParametersRemainAnExactSignature()
    {
        const string source = "class Search { int Read(int? n) => 10; int Read(int n) => 20; }";
        File.WriteAllText(Path.Combine(_directory, "Search.cs"), source);

        var output = await TestCli.Run(_directory, ["inspect", "Search.cs", "Read(int?)"], 0);

        Assert.That(output.Trim(), Is.EqualTo("int Read(int? n) => 10;"));
    }

    [TestCase("stock.L*")]
    [TestCase("Stock.lo*")]
    [TestCase("Sto*.Load")]
    [TestCase("Stock.Lo*(int)")]
    public async Task InspectPattern_RefusesUnmatchedOrMixedSelectors(string selector)
    {
        var output = await TestCli.Run(_directory, ["inspect", "Stock.cs", selector], 1);

        Assert.That(output, Does.Not.Contain("25"));
    }

    [Test]
    public async Task InspectOverloads_ReturnsOnlyActiveDeclarationsInSourceOrder()
    {
        const string source = "interface IStore {\nvoid Save();\n#if OFF\nvoid Save(string value);\n#endif\nvoid Save(int value);\n}";
        var path = Path.Combine(_directory, "IStore.cs");
        File.WriteAllText(path, source);

        var result = await TestCli.Run(_directory, ["inspect", "IStore.cs", "--overloads", "Save"], 0);

        Assert.That(result, Does.StartWith("L2 IStore.Save()").And.Contain("L6 IStore.Save(int)").And.Not.Contain("string"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task InspectOverloads_DoesNotSilentlyTruncateLargeSets()
    {
        var methods = string.Concat(Enumerable.Range(0, 400).Select(i => $"void Order(Item{i} value);\n"));
        File.WriteAllText(Path.Combine(_directory, "Ship.cs"), "interface Ship {\n" + methods + "}");

        var result = await TestCli.Run(_directory, ["inspect", "Ship.cs", "--overloads", "Order"], 1);

        Assert.That(result, Does.Contain("Too many signatures").And.Not.Contain("Item0"));
    }

    [TestCase("--around", "return")]
    [TestCase("--comments")]
    [TestCase("Load")]
    public async Task InspectOverloads_PreventsConflictingSelections(params string[] options)
    {
        var result = await TestCli.Run(_directory, ["inspect", "Stock.cs", "--overloads", "Load", .. options], 1);

        Assert.That(result, Does.Contain("inspect").And.Not.Contain("25"));
    }

    [TestCase("inspect", "Stock.cs", " ")]
    [TestCase("edit", "Stock.cs", "--body", " ", "return;", "--apply")]
    public async Task BlankSelector_IsReportedBeforeInvalidCSharpSyntax(params string[] arguments)
    {
        var path = Path.Combine(_directory, "Stock.cs");
        const string source = "class Stock { void Load( }";
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, arguments.ToList(), 1);

        Assert.That(output, Does.Contain("nonblank method name"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("Stock.cs", "Stock.Load(int)", "int Load(int x)")]
    [TestCase("Stock.vb", "stock.load(integer)", "Load(ByVal x As Integer)")]
    public async Task Inspect_RepeatsRequestedOverloadsAndStopsAtTheFirstMissingMethod(
        string file,
        string selector,
        string signature)
    {
        var path = Path.Combine(_directory, file);
        var original = File.ReadAllBytes(path);

        var output = await TestCli.Run(_directory, ["inspect", file, selector, selector, "Missing", "Load()"], 1);

        Assert.That(output.Split(signature), Has.Length.EqualTo(3));
        Assert.That(output, Does.Contain("Missing").And.Not.Contain("Load()"));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
    }

    [TestCase("Stock.cs", " ")]
    [TestCase("Stock.vb", " ")]
    [TestCase("Stock.cs", "Missing")]
    [TestCase("Stock.vb", "Missing")]
    public async Task UnknownMethod_SuggestsTheFileOutlineBeforeRetry(string file, string selector)
    {
        var path = Path.Combine(_directory, file);
        var original = File.ReadAllText(path);

        var inspection = await TestCli.Run(_directory, ["inspect", file, selector], 1);
        var edit = await TestCli.Run(_directory, ["edit", file, "--body", selector, "80", "--apply"], 1);
        var scoped = await TestCli.Run(_directory, ["edit", file, "--in", selector, "--replace", "25", "80", "--apply"], 1);

        Assert.That(inspection, Does.Contain("inspect with just the file path").And.Not.Contain("25"));
        Assert.That(edit, Does.Contain("inspect with just the file path").And.Not.Contain("Verified"));
        Assert.That(scoped, Does.Contain("inspect with just the file path").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));

        var outline = await TestCli.Run(_directory, ["inspect", file], 0);
        Assert.That(outline, Does.Contain("Load()").And.Not.Contain("25"));

        await TestCli.Run(_directory, ["edit", file, "--in", "Load()", "--replace", "25", "80", "--apply"], 0);

        var position = original.IndexOf("25", StringComparison.Ordinal);
        Assert.That(File.ReadAllText(path), Is.EqualTo(original.Remove(position, 2).Insert(position, "80")));
    }

    [TestCase("Stock.cs", "Stock.Load")]
    [TestCase("Stock.cs", "Load(int)")]
    [TestCase("Stock.cs", "Stock.Load(string)")]
    [TestCase("Stock.cs", "stock.Load()")]
    [TestCase("Stock.vb", "Other.Load(Integer)")]
    [TestCase("Stock.vb", "Stock.Load(Integer, String)")]
    [TestCase("Stock.vb", "Load(")]
    public async Task UnresolvedSelector_StopsAllGroupsBeforeWrites(string file, string selector)
    {
        var first = Path.Combine(_directory, "First.cs");
        File.WriteAllText(first, "class First { int X = 25; }");

        await TestCli.Run(_directory, ["edit", first, "--replace", "25", "80", "--next",
            file, "--in", selector, "--replace", "25", "80", "--apply"], 1);

        Assert.That(File.ReadAllText(first), Is.EqualTo("class First { int X = 25; }"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Stock.cs")), Is.EqualTo(CSharp));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Stock.vb")), Is.EqualTo(VisualBasic));
    }

    [TestCase("Stock.cs", "99", "=> 25;", "=> 99;")]
    [TestCase("Stock.vb", "Return 99", "Return 25", "Return 99")]
    public async Task Body_UsesExplicitEmptyParameterList(string file, string body, string oldText, string newText)
    {
        var path = Path.Combine(_directory, file);
        var original = File.ReadAllText(path);

        await TestCli.Run(_directory, ["edit", file, "--body", "Stock.Load()", body, "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(original.Replace(oldText, newText)));
    }

    [Test]
    public async Task InspectAndEdit_UseTheSameQualifiedRefSignature()
    {
        const string signature = "Stock.Load(ref int)";
        var result = await TestCli.Run(_directory, ["inspect", "Stock.cs", signature], 0);
        await TestCli.Run(_directory, ["edit", "Stock.cs", "--in", signature, "--replace", "25", "80", "--apply"], 0);

        Assert.That(result, Does.Contain("Load(ref int x) => x + 25;"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Stock.cs")),
            Is.EqualTo(CSharp.Replace("ref int x) => x + 25", "ref int x) => x + 80")));
    }

    [TestCase("int Load<T>(int x) => 25; int Load(int x) => 25;", "Stock.Load(int)")]
    [TestCase("static int Load(__arglist) => 25;", "Stock.Load()")]
    public async Task Body_DoesNotGuessWhenTypesCannotDistinguishOverloads(string methods, string selector)
    {
        var source = $"class Stock {{ {methods} }}";
        var file = Path.Combine(_directory, "Stock.cs");
        File.WriteAllText(file, source);

        var error = await TestCli.Run(_directory, ["edit", file, "--body", selector, "80", "--apply"], 1);

        Assert.That(error, Does.Not.Contain("'Stock.Load(int)' or 'Stock.Load(int)'"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [Test]
    public async Task Rename_LeavesTheOtherVisualBasicOverloadAlone()
    {
        var source = """
            Public Partial Class Stock
                Public Overloads Function Load(x As Integer) As Integer
                    Dim sum = x + 25
                    Return sum
                End Function
                Public Overloads Function Load(x As Long) As Long
                    Dim sum = x + 25
                    Return sum
                End Function
            End Class
            """;
        var file = Path.Combine(_directory, "Stock.vb");
        File.WriteAllText(file, source);

        await TestCli.Run(_directory, ["edit", file, "--in", "Stock.Load(Integer)", "--rename", "sum", "total", "--apply"], 0);

        var boundary = source.IndexOf("End Function", StringComparison.Ordinal);
        Assert.That(File.ReadAllText(file), Is.EqualTo(source[..boundary].Replace("sum", "total") + source[boundary..]));
    }

    [TestCase("--properties", "int Id")]
    [TestCase("--add-dependency", "IClock")]
    [TestCase("--add-method", "Sub Tick()\nEnd Sub")]
    public async Task PartialVisualBasicClass_StillRejectsMemberGeneration(string operation, string value)
    {
        await TestCli.Run(_directory, ["edit", "Stock.vb", operation, value, "--apply"], 1);

        Assert.That(File.ReadAllText(Path.Combine(_directory, "Stock.vb")), Is.EqualTo(VisualBasic));
    }
}
