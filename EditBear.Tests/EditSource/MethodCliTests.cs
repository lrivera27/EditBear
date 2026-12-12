using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class MethodCliTests
{
    private const string Overloads = "class A { int Get() => 1; int Get(int value) => value; }";
    private const string Block = "class A { int Get() { return 1; } }";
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

    [TestCase(Overloads, "Missing")]
    [TestCase(Overloads, "Get")]
    [TestCase("class A {\n#if DEBUG\nint Get() => 1;\n#else\nint Get() => 2;\n#endif\n}", "Get")]
    public async Task Inspect_RequiresOneUnconditionalDeclaration(string source, string name)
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
}
