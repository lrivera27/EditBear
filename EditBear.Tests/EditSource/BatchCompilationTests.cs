using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class BatchCompilationTests
{
    private const string Ordinary = "class Store { int Read() => 25; }";
    private const string Compiler = "using Microsoft.CodeAnalysis; class Analyzer { int Read() => 25; }";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-batch-").FullName;
        WriteProject("Shop", Ordinary);
        WriteProject("Tool", Compiler);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Edit_SelectsCompilerReferencesIndependentlyOfProjectOrder(bool compilerFirst)
    {
        const string replacement = "typeof(SyntaxTree).Name.Length";
        var shop = new List<string> { "Shop/Store.cs", "--replace", "25", "30" };
        var tool = new List<string> { "Tool/Store.cs", "--replace", "25", replacement };
        var first = compilerFirst ? tool : shop;
        var second = compilerFirst ? shop : tool;

        var report = await TestCli.Run(_root, ["--summary", "edit", .. first, "--next", .. second, "--apply"], 0);

        Assert.That(report, Does.Contain("Verified 2 files"));
        Assert.That(Read("Shop"), Is.EqualTo(Ordinary.Replace("25", "30")));
        Assert.That(Read("Tool"), Is.EqualTo(Compiler.Replace("25", replacement)));
    }

    [TestCase("#if EXTRA\nusing Microsoft.CodeAnalysis;\n#endif\nclass Store {\n#if EXTRA\nint Read() => 25;\n#endif\n}")]
    [TestCase("using Trees = Microsoft.CodeAnalysis.SyntaxTree; class Store { int Read() => 25; }")]
    [TestCase("class Store { global::Microsoft.CodeAnalysis.SyntaxTree Tree; int Read() => 25; }")]
    public async Task Edit_RecognizesCompilerReferencesInTheOriginalCode(string original)
    {
        // Arrange
        var path = Path.Combine(_root, "Tool", "Store.cs");
        File.WriteAllText(path, original);
        List<string> arguments = ["edit", "--check", "Tool/Store.cs", "--replace", "25",
            "typeof(Microsoft.CodeAnalysis.SyntaxNode).Name.Length", "--preview"];

        // Act
        var result = await TestCli.Run(_root, arguments, 0);

        // Assert
        Assert.That(result, Does.Contain("Would change"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
    }

    [Test]
    public async Task Edit_OneProjectCannotLendItsPrivateReferencesToTheNext()
    {
        const string expression = "typeof(Microsoft.CodeAnalysis.SyntaxTree).Name.Length";

        var error = await TestCli.Run(_root, ["--summary", "edit", "Tool/Store.cs", "--replace", "25", "30",
            "--next", "Shop/Store.cs", "--replace", "25", expression, "--apply"], 1);

        Assert.That(error, Does.Contain("CS0234").And.Contain("No files written"));
        Assert.That(Read("Shop"), Is.EqualTo(Ordinary));
        Assert.That(Read("Tool"), Is.EqualTo(Compiler));
    }

    private void WriteProject(string name, string source)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, name));
        File.WriteAllText(Path.Combine(folder.FullName, name + ".csproj"), "<Project />");
        File.WriteAllText(Path.Combine(folder.FullName, "Store.cs"), source);
    }

    private string Read(string name)
    {
        return File.ReadAllText(Path.Combine(_root, name, "Store.cs"));
    }
}
