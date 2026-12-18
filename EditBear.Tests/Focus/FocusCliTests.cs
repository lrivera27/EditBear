using NUnit.Framework;

namespace EditBear.Tests.Focus;

[TestFixture]
public class FocusCliTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-focus-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("Store.cs", "class Store {\n    int Read() {\n        return 42;\n    }\n}", "return 42;")]
    [TestCase("Store.vb", "Class Store\n    Function Read() As Integer\n        Return 42\n    End Function\nEnd Class", "Return 42")]
    public async Task Focus_CombinesTheImplementationWithATestExample(string path, string code, string result)
    {
        var target = Write(path, code);
        var test = Write("App.Tests/Orders.cs", "class Orders {\n    [Fact]\n    void Check() => Assert.Equal(42, store.Read());\n}");
        Write("bin/Store.cs", "class Generated { string Read() => \"build\"; }");
        Write("obj/Store.cs", "class Generated { string Read() => \"temp\"; }");
        Write("Nested/.git", "gitdir: elsewhere");
        Write("Nested/Store.cs", "class Unrelated { void Read() {} }");

        var output = await TestCli.Run(_directory, ["focus", "rEAd", "Store", "READ"], 0);

        Assert.That(output, Does.Contain(path + ":2").And.Contain(result));
        Assert.That(output, Does.Contain("Orders.cs:2").And.Contain("[Fact]").And.Contain("store.Read()"));
        Assert.That(output, Does.Not.Contain("Generated").And.Not.Contain("Unrelated"));
        Assert.That(File.ReadAllText(target), Is.EqualTo(code));
        Assert.That(File.Exists(test), Is.True);
    }

    [Test]
    public async Task Focus_RanksRelatedTermsAndIncludesExamplesDespiteManyCallers()
    {
        for (var index = 0; index < 30; index++)
        {
            Write($"App/Caller{index}.cs", "class Caller { int Value() => service.Price(); }");
        }

        Write("Elsewhere/Price.cs", "class Price { int PriceWithTax() => 0; }");
        Write("App/Price.cs", "class Service {\n    int Price() => CalculateTax();\n}");
        Write("App/Tests/Check.cs", "class Test { void Verify() => Assert.Equal(4, service.Price()); }");

        var args = new List<string> { "focus", "Price", "CalculateTax", "--root", "App" };
        var output = await TestCli.Run(_directory, args, 0);

        Assert.That(output, Does.StartWith(Path.Combine("App", "Price.cs") + ":2").And.Contain("Check.cs:1"));
        Assert.That(output, Does.Not.Contain("Elsewhere"));
        Assert.That(output, Is.EqualTo(await TestCli.Run(_directory, args, 0)));
    }

    [Test]
    public async Task Focus_ClipsLongLinesAroundTheTermWithoutLosingIt()
    {
        var prefix = new string('a', 5000);
        var suffix = new string('b', 5000);
        Write("Prices.cs", $"class Prices {{\n    string Text() => \"{prefix}OrderLimit{suffix}\";\n}}");

        var output = await TestCli.Run(_directory, ["focus", "OrderLimit"], 0);

        Assert.That(output, Does.Contain("Prices.cs:2").And.Contain("OrderLimit"));
        Assert.That(output.Length, Is.LessThan(2200));
    }

    [Test]
    public async Task Focus_AvoidsDuplicateBodiesWhenSeveralTermsMatch()
    {
        Write("Read.cs", "class Store {\n    int Load() {\n        var sum = Cost();\n        return Tax(sum);\n    }\n}");

        var output = await TestCli.Run(_directory, ["focus", "Cost", "Tax"], 0);

        Assert.That(output, Does.Contain("var sum = Cost()").And.Contain("return Tax(sum)"));
        Assert.That(output.Split("Read.cs:").Length, Is.EqualTo(2));
    }

    [TestCase("unknown", "No matching source")]
    [TestCase("--root", "Usage")]
    [TestCase("--exclude", "Usage")]
    [TestCase("   ", "Usage")]
    [TestCase("A\nB", "Usage")]
    public async Task Focus_ReportsEmptyOrInvalidQueries(string term, string error)
    {
        Write("Store.cs", "class Store {}");

        var output = await TestCli.Run(_directory, ["focus", term], 1);

        Assert.That(output, Does.Contain(error).And.Not.Contain("Verified"));
    }

    [Test]
    public async Task Task_UsesNamesFromStdinAndDoesNotInterpretOptionsOrPaths()
    {
        const string request = "Support OrderStore.SaveOrder for pending records. Add tests. --root Private";
        Write("Private/Unrelated.cs", "class Unrelated {}");
        Write("App/OrderStore.cs", "class OrderStore {\n    void SaveOrder() { Persist(); }\n}");
        Write("App.Tests/Example.cs", "class Example { void Check() => new OrderStore().SaveOrder(); }");

        var output = await TestCli.Run(_directory, ["focus", "--task"], 0, request);

        Assert.That(output, Does.Contain("Persist();").And.Contain("Example.cs").And.Not.Contain("Unrelated"));
    }

    [Test]
    public async Task Task_HandlesPlainWordsAndScope()
    {
        Write("App/Basket.cs", "class Basket { bool Ready() => prices.Length > 0; }");
        Write("Other/Other.cs", "class Other { bool Ready() => prices.Length <= 0; }");

        var output = await TestCli.Run(_directory, ["focus", "--task", "--root", "App"], 0, "handle missing prices");

        Assert.That(output, Does.Contain("Basket.cs").And.Not.Contain("Other.cs"));
    }

    [TestCase(0)]
    [TestCase(8193)]
    public async Task Task_RejectsEmptyAndExcessiveInput(int length)
    {
        var error = await TestCli.Run(_directory, ["focus", "--task"], 1, new string('x', length));

        Assert.That(error, Does.Contain("Usage"));
    }

    [Test]
    public async Task Focus_FindsDistantLiteralsInTheSameLongMethod()
    {
        var middle = string.Concat(Enumerable.Repeat("        ProduceItem();\n", 150));
        Write("Bulk.cs", $"class Bulk {{\n    void Run() {{\n        OpenSession();\n{middle}        CommitChanges();\n    }}\n}}");

        var output = await TestCli.Run(_directory, ["focus", "OpenSession", "CommitChanges"], 0);

        Assert.That(output, Does.Contain("OpenSession();").And.Contain("CommitChanges();"));
        Assert.That(output.Length, Is.LessThan(2000));
    }

    [TestCase("--help", "focus")]
    [TestCase("focus", "--help")]
    public async Task Help_ShowsExamplesForManualAndAutomaticSearch(string first, string second)
    {
        var output = await TestCli.Run(_directory, [first, second], 0);

        Assert.That(output, Does.Contain("focus SaveOrder").And.Contain("focus --task"));
    }

    [Test]
    public async Task Focus_ShowsTheTestTypeAndNamespaceImports()
    {
        Write("App.Tests/Tax.cs", "namespace App {\nusing Xunit;\nclass Checks {\n[Fact] void Case() => TestTax();\n}\n}");

        var output = await TestCli.Run(_directory, ["focus", "TestTax"], 0);

        Assert.That(output, Does.Contain("Tax.cs:4 [Checks | Xunit]").And.Contain("[Fact] void Case()"));
    }

    [Test]
    public async Task Focus_KeepsTheBestLateDeclarationWhenThereAreManyEarlierMatches()
    {
        for (var index = 0; index < 200; index++)
        {
            Write($"Caller{index}.cs", $"class Client{index} {{ void Run() => api.Load(); }}");
        }

        Write("Store.cs", "class Store { public string Load() => \"last\"; }");

        var output = await TestCli.Run(_directory, ["focus", "Load"], 0);

        Assert.That(output, Does.StartWith("Store.cs:1").And.Contain("last"));
        Assert.That(output.Length, Is.LessThan(4300));
    }

    private string Write(string path, string source)
    {
        var file = Path.Combine(_directory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? _directory);
        File.WriteAllText(file, source);
        return file;
    }
}
