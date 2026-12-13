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
    public async Task Interactive_UsesQuotedSignatureForCompletionAndApply()
    {
        const string yaml = """
            steps:
              - edit:
                  from: Stock.cs
                  in: 'Stock.Load(ref int)'
            :complete
                  find: '25'
                  replace: '80'
            :apply
            """;
        var result = await TestCli.Run(_directory, ["batch", "--interactive"], 0, yaml);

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
