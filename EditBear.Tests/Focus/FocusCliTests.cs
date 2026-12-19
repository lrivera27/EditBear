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

    [Test]
    public async Task Task_ShowsOverloadsWithTheRequestedCallbackTypeFirst()
    {
        var others = string.Concat(Enumerable.Range(1, 12)
            .Select(i => $"    void ProcessAsync(Func<Other{i}, Task<Block>> action) => Ignore();\n"));
        var source = "class Queue {\n" + others
            + "    void ProcessAsync(Func<Block, Task<Block>> action) => Forward();\n"
            + "    void ProcessAsync(Task<Block> task, Func<Block,Task<Block>> action) => Await();\n}";
        Write("Queue.cs", source);

        var output = await TestCli.Run(_directory, ["focus", "--task"], 0,
            "The ProcessAsync overloads taking a Func<Block,Task<Block>> lose the original block.");

        Assert.That(output, Does.StartWith("Queue.cs:14").And.Contain("Forward();").And.Contain("Await();"));
    }

    [Test]
    public async Task Task_FindsAHelperWhenThePublicEntryPointDelegates()
    {
        Write("Audio.cs", "class Audio { bool IsClipped() => new Detector().Check(); }");
        Write("Detector.cs", "class Detector {\n    bool Check() => samples.Any(sample => sample.peak > limit);\n}");
        Write("App.Tests/DetectorTests.cs", "class DetectorTests { [Fact] void Limit() => Verify(samples, peak); }");

        var output = await TestCli.Run(_directory, ["focus", "--task"], 0,
            "IsClipped() throws AudioException when comparing samples with a peak above the limit.");

        Assert.That(output, Does.Contain("IsClipped()").And.Contain("sample.peak > limit").And.Contain("DetectorTests.cs"));
    }

    [Test]
    public async Task Task_PrefersTheRelatedMethodOverConstructorsAndExamples()
    {
        var calls = string.Concat(Enumerable.Range(1, 15).Select(i => $"    Project(Other{i} other) => Ignore();\n"));
        Write("Project.cs", "class Project {\n" + calls + "    Project Combine(Project[] inputs) => Fold(inputs);\n}");
        Write("App.Tests/CombineTests.cs", "class CombineTests { [Fact] void Multiple() => Project.Combine(rows); }");

        var output = await TestCli.Run(_directory, ["focus", "--task"], 0,
            "Extend Project with CombineAll<TInput>(params IList<TInput>[] items). Preserve the semantics of Combine.");

        Assert.That(output, Does.Contain("Fold(inputs);").And.Contain("CombineTests.cs"));
    }

    [Test]
    public async Task Focus_AnExcerptFromALongMethodDoesNotHideTheNextDeclaration()
    {
        var filler = string.Concat(Enumerable.Repeat("        Dispatch();\n", 125));
        Write("Service.cs", "class Service {\n    void Send() {\n" + filler
            + "        Flush();\n    }\n    bool Read() {\n" + filler[..300] + "        return Receive();\n    }\n}");

        var output = await TestCli.Run(_directory, ["focus", "Flush", "Read"], 0);

        Assert.That(output, Does.Contain("Flush();").And.Contain("return Receive();"));
    }

    [Test]
    public async Task Task_RanksExactTypesAndUncommonWordsWithoutRepeatingDeclarations()
    {
        for (var index = 0; index < 25; index++)
        {
            Write($"App/Clients/Client{index}.cs", "class Client { void Send() => store.Send(record); }");
        }

        Write("App/MailQueue.cs", "class MailQueue {\n    void Send() => store.Enqueue(record);\n}");
        Write("App/Badges.cs", "class Badges {\n    bool Contains(string badge) => expiredBadges.Contains(badge);\n}");

        var output = await TestCli.Run(_directory, ["focus", "--task"], 0,
            "Prevent MailQueue from accepting expired badges when a client calls Send().");

        Assert.That(output, Does.Contain("MailQueue.cs").And.Contain("store.Enqueue").And.Contain("expiredBadges"));
    }

    [Test]
    public async Task Task_KeepsARequestedNegativeNumberInViewDespiteCommonMatches()
    {
        var declarations = string.Concat(Enumerable.Range(0, 20).Select(i => $"    int Get(Data{i} item) => {i};\n"));
        Write("Read.cs", "class Reader {\n" + declarations + "    int Missing() => -555;\n}");

        var output = await TestCli.Run(_directory, ["focus", "--task"], 0,
            "Reader should not treat -555 from Missing() as a valid result of Get().");

        Assert.That(output, Does.Contain("Missing() => -555;"));
    }

    [TestCase("Legacy.cs", "LoadInvoice", "")]
    [TestCase("Legacy.vb", "--task", "Fix LoadInvoice in the customer store.")]
    public async Task Focus_ReportsUnsupportedEncodingAndKeepsReadableMatches(string legacy, string term, string request)
    {
        var file = Write(legacy, string.Empty);
        var original = new byte[] { 0x2F, 0x2F, 0x20, 0xE1, 0x0A };
        File.WriteAllBytes(file, original);
        Write("Shop/Invoices.cs", "class Store { int LoadInvoice() => 21; }");
        Write("Shop.Tests/Invoices.cs", "class Tests { void Check() => Assert.AreEqual(21, shop.LoadInvoice()); }");

        var output = await TestCli.Run(_directory, ["focus", term], 0, request);

        Assert.That(output, Does.Contain("LoadInvoice() => 21").And.Contain("shop.LoadInvoice()"));
        Assert.That(output, Does.Contain("Unsupported encoding").And.Contain(legacy));
        Assert.That(File.ReadAllBytes(file), Is.EqualTo(original));
    }

    [Test]
    public async Task Focus_CountsSkippedFilesInSourceOrderEvenWhenNothingMatches()
    {
        foreach (var path in new List<string> { "Late.cs", "First.vb", "obj/Generated.cs" })
        {
            var file = Write(path, string.Empty);
            File.WriteAllBytes(file, [0xEF, 0xBB, 0xBF, 0xFF]);
        }

        var output = await TestCli.Run(_directory, ["focus", "missing"], 1);

        Assert.That(output, Does.Contain("No matching source").And.Contain("Unsupported encoding"));
        Assert.That(output, Does.Contain("First.vb").And.Contain("1 more").And.Not.Contain("Late.cs"));
        Assert.That(output, Does.Not.Contain("Generated.cs"));
    }

    [Test]
    public async Task Focus_HonorsSupportedUnicodePreamblesBesideASkippedFile()
    {
        var invalid = Write("Broken.cs", string.Empty);
        File.WriteAllBytes(invalid, [0xFF, 0xFE, 0x41]);
        var valid = Write("Store.vb", string.Empty);
        const string source = "Class Store\n    Public Function ReadTitle() As String\n        Return \"Olá\"\n    End Function\nEnd Class";
        File.WriteAllText(valid, source, System.Text.Encoding.Unicode);

        var output = await TestCli.Run(_directory, ["focus", "ReadTitle"], 0);

        Assert.That(output, Does.Contain("Olá").And.Contain("Store.vb").And.Contain("Broken.cs"));
        Assert.That(File.ReadAllText(valid), Is.EqualTo(source));
    }

    [Test]
    public async Task Focus_DoesNotTreatAnIoFailureAsAnEncodingProblem()
    {
        Write("Invoice.cs", "class Invoice { int Price() => 125; }");
        var path = Write("Tax.cs", "class Tax { int Price() => 12; }");
        using var held = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var output = await TestCli.Run(_directory, ["focus", "Price"], 1);

        Assert.That(output, Does.Contain("Could not read source").And.Not.Contain("Unsupported encoding"));
        Assert.That(output, Does.Not.Contain("Price() => 125"));
    }

    [Test]
    public async Task Focus_SkippingAnEncodingDoesNotWeakenAProjectEdit()
    {
        const string code = "class Invoice { public int Price() => 125; }";
        var target = Write("Invoice.cs", code);
        var skipped = Write("Other.cs", string.Empty);
        File.WriteAllBytes(skipped, [0xE1]);

        var excerpt = await TestCli.Run(_directory, ["focus", "Price"], 0);
        var refusal = await TestCli.Run(_directory, ["rename", "Invoice.Price", "Cost", "--apply"], 1);

        Assert.That(excerpt, Does.Contain("125").And.Contain("Other.cs"));
        Assert.That(refusal, Does.Contain("Unsupported encoding").And.Contain("Other.cs"));
        Assert.That(File.ReadAllText(target), Is.EqualTo(code));
    }

    private string Write(string path, string source)
    {
        var file = Path.Combine(_directory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? _directory);
        File.WriteAllText(file, source);
        return file;
    }
}
