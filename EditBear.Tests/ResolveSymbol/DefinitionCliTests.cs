using NUnit.Framework;

namespace EditBear.Tests.ResolveSymbol;

[TestFixture]
public class DefinitionCliTests
{
    private static readonly string StorePath = Path.Combine("Domain", "Store.cs");
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-definition-").FullName;
        Directory.CreateDirectory(Path.Combine(_directory, "Domain"));
        Write(StorePath, """
            namespace Stock;
            public class Store
            {
                public int Load(int id) => id;
                public int Load(string key) => key.Length;
            }
            """);
        Write("Other.cs", "namespace Old; public class Store { public int Load(int id) => id; }");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private void Write(string file, string text)
    {
        File.WriteAllText(Path.Combine(_directory, file), text);
    }

    [TestCase("s.Load(1)", "9", "4:16  Stock.Store.Load(int)")]
    [TestCase("s.Load(\"a\")", "7", "5:16  Stock.Store.Load(string)")]
    [TestCase("new Stock.Store()", "15", "2:14  Stock.Store")]
    public async Task Definition_SelectsTheBoundIdentifier(string expression, string column, string expected)
    {
        Write("Screen.cs", $"class Screen {{ object Run(Stock.Store s) =>\r\n    {expression}; }}");

        var output = await TestCli.Run(_directory, ["definition", "Screen.cs", "2", column], 0);

        Assert.That(output.TrimEnd(), Is.EqualTo($"Definition {StorePath}:{expected}"));
    }

    [TestCase("0", "1", "Usage")]
    [TestCase("1", "-3", "Usage")]
    [TestCase("line", "2", "Usage")]
    [TestCase("1", "2147483648", "Usage")]
    [TestCase("3", "1", "outside")]
    [TestCase("2", "19", "outside")]
    [TestCase("2", "4", "identifier")]
    [TestCase("2", "6", "identifier")]
    [TestCase("2", "16", "identifier")]
    public async Task Definition_RejectsInvalidCoordinatesAndTrivia(string line, string column, string expected)
    {
        Write("Screen.cs", "class Screen { int Run(Stock.Store s) =>\n    s.Load(1); }  ");

        var error = await TestCli.Run(_directory, ["definition", "Screen.cs", line, column], 1);

        Assert.That(error, Does.Contain(expected).And.Not.Contain("Definition "));
    }

    [TestCase("Stock", "s.Load(default)", "Cannot resolve")]
    [TestCase("Stock", "s.Missing(1)", "Cannot resolve")]
    [TestCase("Old", "s.Load(d)", "runtime")]
    public async Task Definition_RejectsUnboundCalls(string owner, string expression, string expected)
    {
        Write("Screen.cs", $"class Screen {{ int Run({owner}.Store s, dynamic d) =>\n    {expression}; }}");

        var error = await TestCli.Run(_directory, ["definition", "Screen.cs", "2", "7"], 1);

        Assert.That(error, Does.Contain(expected).And.Not.Contain("Definition "));
    }

    [Test]
    public async Task Definition_StopsOnAnIncompleteScan()
    {
        Write("Screen.cs", "class Screen { int Run(Stock.Store s) =>\n    s.Load(1); }");
        Write("Conditional.cs", "#if FEATURE\nclass Extra {}\n#endif");

        var error = await TestCli.Run(_directory, ["definition", "Screen.cs", "2", "7"], 1);

        Assert.That(error, Does.Contain("Search incomplete").And.Contain("Conditional.cs").And.Not.Contain("Definition "));
    }

    [TestCase("1", "16", "int")]
    [TestCase("2", "17", "System.Math.Abs(int)")]
    public async Task Definition_IdentifiesFrameworkMetadata(string line, string column, string signature)
    {
        Write("Screen.cs", "class Screen { int Run() =>\n    System.Math.Abs(-1); }");

        var output = await TestCli.Run(_directory, ["definition", "Screen.cs", line, column], 0);

        Assert.That(output.TrimEnd(), Is.EqualTo($"Metadata {signature} (no source location)"));
    }

    [TestCase("// Load", "4")]
    [TestCase("string label = \"Load\";", "17")]
    public async Task Definition_RejectsCommentsAndStrings(string text, string column)
    {
        Write("Screen.cs", $"class Screen {{\n{text}\n}}");

        var error = await TestCli.Run(_directory, ["definition", "Screen.cs", "2", column], 1);

        Assert.That(error, Does.Contain("identifier").And.Not.Contain("Definition "));
    }

    [Test]
    public async Task Definition_HonorsTrustedReferences()
    {
        Write("Screen.cs", "using NUnit.Framework;\nclass Screen { TestAttribute field; }");
        var library = typeof(Assert).Assembly.Location;

        var error = await TestCli.Run(_directory, ["definition", "Screen.cs", "2", "16"], 1);
        var resolved = await TestCli.Run(_directory, ["--reference", library, "definition", "Screen.cs", "2", "16"], 0);

        Assert.That(error, Does.Contain("--reference"));
        Assert.That(resolved.TrimEnd(), Is.EqualTo("Metadata NUnit.Framework.TestAttribute (no source location)"));
    }

    [Test]
    public async Task Definitions_StillListsAllNameCandidates()
    {
        var output = await TestCli.Run(_directory, ["definitions", "Load"], 0);

        Assert.That(output.TrimEnd(), Is.EqualTo(string.Join(Environment.NewLine,
            "Definition", $" {StorePath}:4,5", " Other.cs:1", "Load name candidates: 3")));
    }
}
