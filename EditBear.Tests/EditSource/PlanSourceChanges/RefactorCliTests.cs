using NUnit.Framework;

namespace EditBear.Tests.EditSource.PlanSourceChanges;

[TestFixture]
public class RefactorCliTests
{
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-refactor-").FullName;
        _path = Path.Combine(_directory, "A.cs");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Rename_ChangesOnlyTheLocalAndItsReferences(string mode, bool apply)
    {
        const string source = "class A { string Other() => \"sum\"; int Get(int x) { /* sum */ " +
            "var sum = x; sum += 1; return sum * sum; } int Next(int sum) => sum; }";
        File.WriteAllText(_path, source);

        var output = await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Get", "--rename", "sum", "total", mode], 0);

        var expected = source.Replace("var sum = x; sum += 1; return sum * sum;", "var total = x; total += 1; return total * total;");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(apply ? expected : source));
        Assert.That(output, Does.Contain(apply ? "Verified" : "Would change"));
    }

    [TestCase("int Get(int sum) => sum;", "total")]
    [TestCase("int Get(int total) { var sum = 1; return sum; }", "total")]
    [TestCase("int Get() { var sum = 1; return sum; }", "class")]
    [TestCase("int Get() { var sum = 1; return sum; }", "x + y")]
    [TestCase("int Get() { var sum = 1; return sum + total; }", "total")]
    [TestCase("int Get() { var sum = 1; return this.sum + sum; }", "total")]
    [TestCase("string Get() { var sum = 1; return nameof(sum); }", "total")]
    [TestCase("object Get() { var sum = 1; return new { sum }; }", "total")]
    [TestCase("bool Get(object x) { var sum = 1; return x is sum; }", "total")]
    public async Task Rename_RejectsCollisionsAndUncertainReferences(string method, string newName)
    {
        var source = $"class A {{ {method} }}";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Get", "--rename", "sum", newName, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("=> (x + y) * 2;", "=> Scale(x, y);")]
    [TestCase("{ return(x + y) * 2; }", "{ return Scale(x, y); }")]
    public async Task Extract_ForwardsParametersAndPreservesTrailingComments(string body, string expected)
    {
        var source = $"class A\r\n{{\r\n\tint Get(int x, int y) {body} // keep\r\n\tint Other() => 1;\r\n}}";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Get", "--extract", "Scale", "--apply"], 0);

        const string helper = "\tprivate static int Scale(int x, int y) => (x + y) * 2;\r\n";
        var edited = source.Replace(body, expected).Replace("// keep\r\n", "// keep\r\n\r\n" + helper);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(edited));
    }

    [TestCase("int Get(int x) => x; int Scale() => 0;")]
    [TestCase("int Get(int x) { x++; return x; }")]
    [TestCase("int Get(int x) => Read(x);")]
    [TestCase("string Get(int x) => nameof(x);")]
    [TestCase("bool Get(object x, int Foo) => x is Foo;")]
    [TestCase("object Get(object x, int Foo) => x as Foo;")]
    [TestCase("int Get(ref int x) => ++x;")]
    [TestCase("int Get(int x) => x + fieldValue;")]
    [TestCase("int Get(int x) => x; int Get() => 0;")]
    public async Task Extract_RejectsAmbiguityAndUnsupportedCalculations(string method)
    {
        var source = $"class A {{ {method} }}";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "A.cs", "--in", "Get", "--extract", "Scale", "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }
}
