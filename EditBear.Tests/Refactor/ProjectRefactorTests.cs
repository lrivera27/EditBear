using NUnit.Framework;

namespace EditBear.Tests.Refactor;

[TestFixture]
public class ProjectRefactorTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-project-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private void Write(string path, string text)
    {
        File.WriteAllText(Path.Combine(_directory, path), text);
    }

    [Test]
    public async Task ProjectCheck_ShowsDistinctFailuresInOneResponseWithoutWriting()
    {
        const string first = "class A { int Run() => 12; }";
        const string second = "class B { int Run() => 12; }";
        Write("A.cs", first);
        Write("B.cs", second);

        var error = await TestCli.Run(_directory,
            ["edit", "--check", "A.cs", "--replace", "12", "MissingA", "--next", "B.cs", "--replace", "12", "MissingB", "--apply"], 1);

        Assert.That(error, Does.Contain("MissingA").And.Contain("MissingB").And.Contain("No files written"));
        Assert.That(Read("A.cs"), Is.EqualTo(first));
        Assert.That(Read("B.cs"), Is.EqualTo(second));
    }

    private string Read(string path)
    {
        return File.ReadAllText(Path.Combine(_directory, path));
    }

    [Test]
    public async Task Batch_RebindsAnUnchangedCallerAfterTheDeclarationChanges()
    {
        Write("Store.cs", "class Store { public int Load(object id) => 0; }");
        Write("Page.cs", "class Page { int Get(Store s) => s.Load(25); }");
        Write("Other.cs", "class Other { int Load(int id) => id; int Get() => Load(25); }");

        await TestCli.Run(_directory, ["refactor", "rename", "Other.Load", "Read",
            "--then", "edit", "Store.cs", "--replace", "object id", "int id",
            "--then", "change-calls", "Store.Load(int)", "--argument", "1", "--replace", "25", "50", "--apply"], 0);

        Assert.That(Read("Store.cs"), Does.Contain("Load(int id)"));
        Assert.That(Read("Page.cs"), Does.Contain("s.Load(50)"));
        Assert.That(Read("Other.cs"), Does.Contain("Read(25)"));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task Batch_UsesUpdatedSymbolsAndWritesEachFileOnce(string mode)
    {
        const string store = """
            namespace Sales;
            interface IStock { int Load(int id); }
            class Stock : IStock
            {
                public int Load(int id) => id;
                public int Load(string key) => key.Length;
            }
            """;
        const string page = """
            using Sales;
            using static System.Math;
            namespace Views;
            class Page
            {
                int Run(IStock stock)
                {
                    var local = new Stock();
                    return local.Load(25) + stock.Load(id: 25) + local.Load("25") + local.Load(Abs(-10));
                }
            }
            """;
        const string archive = "namespace Old; class Stock { int Load(int id) => id; int Fetch() => Load(25); }";
        Write("Stock.cs", store);
        Write("Page.cs", page);
        Write("Archive.cs", archive);

        var result = await TestCli.Run(_directory, ["--summary", "refactor",
            "change-calls", "Sales.Stock.Load(int)", "--argument", "1", "--replace", "25", "50",
            "--then", "change-signature", "Sales.Stock.Load(int)", "--add", "bool active", "--argument", "true",
            "--then", "rename", "Sales.Stock.Load(int,bool)", "Fetch",
            "--then", "edit", "Page.cs", "--in", "Run", "--rename", "local", "live", mode], 0);

        var apply = mode == "--apply";
        var expectedStore = store.Replace("Load(int id)", "Fetch(int id, bool active)");
        var expectedPage = page.Replace("local", "live").Replace("Load(25)", "Fetch(50, true)")
            .Replace("Load(id: 25)", "Fetch(id: 50, active: true)").Replace("Load(Abs(-10))", "Fetch(Abs(-10), true)");
        Assert.That(Read("Stock.cs"), Is.EqualTo(apply ? expectedStore : store));
        Assert.That(Read("Page.cs"), Is.EqualTo(apply ? expectedPage : page));
        Assert.That(Read("Archive.cs"), Is.EqualTo(archive));
        Assert.That(result.Contains("Verified 2 files"), Is.EqualTo(apply));
        Assert.That(result.Contains("Planned declarations"), Is.EqualTo(!apply));
        Assert.That(result, Does.Contain("Scope includes IStock callers"));
        Assert.That(result.Split("🐻").Length - 1, Is.EqualTo(apply ? 1 : 0));
    }

    [TestCase(true, "--preview")]
    [TestCase(true, "--apply")]
    [TestCase(false, "--apply")]
    public async Task Edit_ValidatesAdjacentReplacementsTogether(bool fromProject, string mode)
    {
        const string source = "class Item { int Run() => 5; }";
        Write("App.csproj", "<Project />");
        var folder = Directory.CreateDirectory(Path.Combine(_directory, "Models")).FullName;
        var path = Path.Combine("Models", "Item.cs");
        Write(path, source);

        var directory = fromProject ? _directory : folder;
        var file = fromProject ? path : "Item.cs";
        await TestCli.Run(directory, ["edit", file, "--replace", "=>", "{ return", "--replace", "5;", "5; }", mode], 0);

        var expected = mode == "--apply" ? "class Item { int Run() { return 5; } }" : source;
        Assert.That(Read(path), Is.EqualTo(expected));
    }

    [Test]
    public async Task Edit_BindsLocalAfterReplacementsAndUsesRenamedLocalInLaterEdits()
    {
        Write("Item.cs", "class Item { int Run() => 5; }");

        await TestCli.Run(_directory, ["edit", "Item.cs", "--replace", "=>", "{ var count =",
            "--replace", "5;", "5; return count; }", "--in", "Run", "--rename", "count", "total",
            "--replace", "return total;", "return total + 1;", "--apply"], 0);

        Assert.That(Read("Item.cs"), Is.EqualTo("class Item { int Run() { var total = 5; return total + 1; } }"));
    }

    [TestCase("edit", "missingName", "CS0103")]
    [TestCase("edit", "true", "CS0029")]
    [TestCase("edit", "Other()", "CS1955")]
    public async Task ProjectEdit_RejectsNewCompilerErrorsBeforeAnyWrite(string command, string value, string code)
    {
        // An unrelated missing field type or another file's import should not trigger a DLL suggestion
        const string source = "class Item { MissingType broken; int Run() => 5; }";
        Write("App.csproj", "<Project />");
        Write("Item.cs", source);
        Write("Other.cs", "using MissingPackage; class Other { int Id = 1; }");

        var output = await TestCli.Run(_directory, [command, "Other.cs", "--replace", "Id = 1", "Id = 2",
            "--next", "Item.cs", "--in", "Run", "--replace", "5", value, "--apply"], 1);

        Assert.That(output, Does.Contain(code).And.Not.Contain("Verified").And.Not.Contain("--reference"));
        Assert.That(Read("Other.cs"), Does.Contain("Id = 1"));
        Assert.That(Read("Item.cs"), Is.EqualTo(source));
    }

    [TestCase("int Read() => Missing; int Read(int id) => 5;")]
    [TestCase("int First = Missing; int Second = 5;")]
    [TestCase("int First = Missing, Second = 5;")]
    [TestCase("int Read() { int First() => Missing; int Second() => 5; return 0; }")]
    public async Task ExplicitCheck_RejectsIdenticalErrorInAnotherDeclaration(string members)
    {
        var source = $"class Item {{ {members} }}";
        Write("Item.cs", source);

        var error = await TestCli.Run(_directory, ["edit", "--check", "Item.cs",
            "--replace", "Missing", "4", "--replace", "5", "Missing", "--apply"], 1);

        Assert.That(error, Does.Contain("CS0103").And.Contain("Missing"));
        Assert.That(Read("Item.cs"), Is.EqualTo(source));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task ProjectCheck_ReportsThreeDistinctErrorsInSourceOrder(string mode)
    {
        const int count = 24;
        var files = new Dictionary<string, string>();
        for (var index = count - 1; index >= 0; index--)
        {
            var path = $"Item{index:D2}.cs";
            var source = $"class Item{index} {{ int Read() => 25; int Other() => Missing; }}";
            Write(path, source);
            files.Add(path, source);
        }

        var error = await TestCli.Run(_directory, ["--summary", "edit", "--check", .. files.Keys,
            "--in", "Read", "--replace", "25", "Missing + Zebra + Apple + Extra", mode], 1);

        Assert.That(error, Does.Contain("No files written").And.Not.Contain("Verified").And.Not.Contain("Extra"));
        var messages = error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.That(messages, Has.Length.EqualTo(3));
        Assert.That(messages[0], Does.Contain("Item00.cs(").And.Contain("Missing"));
        Assert.That(messages[1], Does.Contain("Item00.cs(").And.Contain("Zebra"));
        Assert.That(messages[2], Does.Contain("Item00.cs(").And.Contain("Apple"));
        foreach (var file in files)
        {
            Assert.That(Read(file.Key), Is.EqualTo(file.Value));
        }
    }

    [Test]
    public async Task ProjectCheck_RejectsAnExtraOccurrenceInTheSameDeclaration()
    {
        const string source = "class Item { int Read() => Missing + 25; }";
        Write("Item.cs", source);

        var error = await TestCli.Run(_directory, ["edit", "--check", "Item.cs", "--replace", "25", "Missing", "--apply"], 1);

        Assert.That(error, Does.Contain("CS0103").And.Contain("Missing").And.Contain("No files written"));
        Assert.That(Read("Item.cs"), Is.EqualTo(source));
    }

    [Test]
    public async Task ExplicitCheck_AllowsLineShiftsBeforeAnExistingError()
    {
        const string source = "class Item { int Read() => Missing; }";
        Write("Item.cs", source);

        await TestCli.Run(_directory, ["edit", "--check", "Item.cs", "--replace", "=>", "=>\n", "--apply"], 0);

        Assert.That(Read("Item.cs"), Is.EqualTo(source.Replace("=>", "=>\n")));
    }

    [Test]
    public async Task ExplicitCheck_AllowsUnchangedPreexistingErrors()
    {
        Write("Item.cs", "class Item { MissingType broken; int Run() => 5; }");

        await TestCli.Run(_directory, ["edit", "--check", "Item.cs", "--replace", "5", "7", "--apply"], 0);

        Assert.That(Read("Item.cs"), Does.Contain("=> 7;"));
    }

    [TestCase("bad", "CS0103")]
    [TestCase("missing", "Could not find")]
    public async Task Batch_BlocksNewFileAndEarlierUpdatesOnLateFailure(string scenario, string expected)
    {
        const string original = "namespace Models; public class Item { public int Read() => 3; }";
        Write("Item.cs", original);
        var last = scenario == "bad"
            ? new List<string> { "edit", "Item.cs", "--in", "Load", "--replace", "3", "missing" }
            : ["rename", "Item.Missing", "Next"];

        var output = await TestCli.Run(_directory, ["--summary", "refactor", "rename", "Item.Read", "Load",
            "--then", "extract-interface", "Item.cs", "IItem.cs", "--then", .. last, "--apply"], 1);

        Assert.That(output, Does.Contain(expected).And.Not.Contain("🐻"));
        Assert.That(Read("Item.cs"), Is.EqualTo(original));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task Reorder_NamesArgumentsWithoutMovingSideEffects()
    {
        const string source = """
            interface IJob { int Run(int left, int right); }
            class Job : IJob { public int Run(int a, int b) => a - b; }
            class Client { int Go(IJob job, int i) => job.Run(i++, i++) + new Job().Run(1, 2); }
            """;
        Write("Job.cs", source);

        await TestCli.Run(_directory, ["change-signature", "Job.Run(int,int)", "--reorder", "b,a", "--apply"], 0);

        Assert.That(Read("Job.cs"), Is.EqualTo(source.Replace("int left, int right", "int right, int left")
            .Replace("int a, int b", "int b, int a").Replace("i++, i++", "left: i++, right: i++").Replace("1, 2", "a: 1, b: 2")));
    }

    [Test]
    public async Task ParameterRename_UsesOrdinalAcrossContractsAndNamedArguments()
    {
        const string source = """
            interface IJob { int Run(int id); }
            class Job : IJob { public int Run(int key) => key + 2; }
            class Client { int Go(IJob job, int id) => job.Run(id: id) + new Job().Run(key: id); }
            """;
        Write("Job.cs", source);

        await TestCli.Run(_directory, ["change-signature", "Job.Run(int)", "--rename", "key", "itemId", "--apply"], 0);

        Assert.That(Read("Job.cs"), Is.EqualTo(source.Replace("Run(int id)", "Run(int itemId)").Replace("key", "itemId")
            .Replace("Run(id: id)", "Run(itemId: id)")));
    }

    [TestCase("int unused, int id", "2, 1")]
    [TestCase("int id, int unused", "1, 2")]
    public async Task Remove_DropsOnlyTheSelectedParameterAndArgument(string parameters, string arguments)
    {
        Write("Job.cs", $"class Job {{ int Run({parameters}) => id; int Go() => Run({arguments}); }}");

        await TestCli.Run(_directory, ["change-signature", "Job.Run(int,int)", "--remove", "unused", "--apply"], 0);

        Assert.That(Read("Job.cs"), Is.EqualTo("class Job { int Run(int id) => id; int Go() => Run(1); }"));
    }

    [TestCase("int Run(int id) => id; int Go(int x) => Run(x);")]
    [TestCase("int Run(int id) => 1; int Go(int x) => Run(x++);")]
    [TestCase("int Run(int id) => 1; int Go(int x) => Run(System.Math.Abs(x));")]
    public async Task Remove_DoesNotDropUsedValuesOrSideEffects(string members)
    {
        var source = $"class Job {{ {members} }}";
        Write("Job.cs", source);

        await TestCli.Run(_directory, ["change-signature", "Job.Run(int)", "--remove", "id", "--apply"], 1);

        Assert.That(Read("Job.cs"), Is.EqualTo(source));
    }

    [Test]
    public async Task Rename_RejectsCaptureEvenWhenBothBindingsCompile()
    {
        const string source = """
            class Parent { public int Fetch() => 2; }
            class Widget : Parent { public int Run() => 1; int Use() => Fetch(); }
            """;
        Write("Widget.cs", source);

        var output = await TestCli.Run(_directory, ["rename", "Widget.Run", "Fetch", "--apply"], 1);

        Assert.That(output, Does.Contain("change binding"));
        Assert.That(Read("Widget.cs"), Is.EqualTo(source));
    }

    [Test]
    public async Task ExtractInterface_ProducesGenericMethodsAndCollectionsForLaterSteps()
    {
        const string source = """
            using System.Collections.Generic;
            namespace Sales;
            public class Catalog<T> where T : class
            {
                public IReadOnlyList<T> Entries { get; private set; } = new List<T>();
                public U Load<U>(U value) where U : class => value;
                private string Secret() => "secret";
            }
            class Client { string Read(Catalog<string> model) => model.Load("yes"); }
            """;
        Write("Catalog.cs", source);

        await TestCli.Run(_directory, ["refactor", "extract-interface", "Catalog.cs", "ICatalog.cs",
            "--then", "rename", "ICatalog.Load", "Fetch", "--apply"], 0);

        Assert.That(Read("Catalog.cs"), Does.Contain("Catalog<T> : ICatalog<T>").And.Contain("model.Fetch("));
        Assert.That(Read("ICatalog.cs"), Does.Contain("using System.Collections.Generic;")
            .And.Contain("interface ICatalog<T>").And.Contain("where T : class")
            .And.Contain("IReadOnlyList<T> Entries { get; }").And.Contain("U Fetch<U>(U value)")
            .And.Contain("where U : class").And.Not.Contain("Secret"));
    }

    [TestCase("Assert.That(1, Is.EqualTo(1));", "CS0103")]
    [TestCase("var marker = new TestAttribute();", "CS0246")]
    public async Task Reference_SuppliesMissingTypesForAnOfflineCheck(string body, string code)
    {
        const string source = "using NUnit.Framework; class Example { void Verify() { } }";
        Write("Example.cs", source);
        var edit = new List<string> { "edit", "--check", "Example.cs", "--body", "Verify", body, "--apply" };

        var failure = await TestCli.Run(_directory, edit, 1);
        Assert.That(failure, Does.Contain(code).And.Contain("No files written").And.Contain("--reference Library.dll"));
        Assert.That(Read("Example.cs"), Is.EqualTo(source));

        var library = typeof(Assert).Assembly.Location;
        await TestCli.Run(_directory, ["--reference", library, .. edit], 0);

        Assert.That(Read("Example.cs"), Does.Contain(body));
    }

    [TestCase("Missing.dll")]
    [TestCase("Broken.dll")]
    public async Task Reference_RejectsInvalidAssembliesBeforeWriting(string path)
    {
        const string source = "class Item { int Read() => 1; }";
        Write("Item.cs", source);
        Write("Broken.dll", "not a managed assembly");

        var error = await TestCli.Run(_directory, ["--reference", path, "rename", "Item.Read", "Fetch", "--apply"], 1);

        Assert.That(error, Does.Not.Contain("Unhandled exception"));
        Assert.That(Read("Item.cs"), Is.EqualTo(source));
    }

    [Test]
    public async Task Rename_LeavesOtherClaudeWorktreesUntouched()
    {
        var worktree = Directory.CreateDirectory(Path.Combine(_directory, ".claude/worktrees/feature")).FullName;
        const string caller = "class Page { int Get(Store store) => store.Load(); }";
        Write("Store.cs", "class Store { public int Load() => 1; }");
        Write("Page.cs", caller);
        Write(".claude/worktrees/feature/Other.cs", "class Other { int Get(Store store) => store.Load(); }");

        var result = await TestCli.Run(_directory, ["rename", "Store.Load", "Fetch", "--apply"], 0);

        Assert.That(result, Does.Contain("Verified 2 written files"));
        Assert.That(Read("Store.cs"), Does.Contain("int Fetch()"));
        Assert.That(Read("Page.cs"), Does.Contain("store.Fetch()"));
        Assert.That(Read(".claude/worktrees/feature/Other.cs"), Does.Contain("store.Load()"));
        var search = await TestCli.Run(worktree, ["find", "Load"], 0);
        Assert.That(search, Does.Contain("Other.cs"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Rename_SkipsNestedGitCheckoutsAndCanTargetThemDirectly(bool linked)
    {
        Directory.CreateDirectory(Path.Combine(_directory, ".git"));
        var checkout = Directory.CreateDirectory(Path.Combine(_directory, "branches/Blue Branch")).FullName;
        var marker = Path.Combine(checkout, ".git");
        if (linked)
        {
            File.WriteAllText(marker, "gitdir: ../../.git/worktrees/blue");
        }
        else
        {
            Directory.CreateDirectory(marker);
        }

        const string client = "class Page { int Get(Store store) => store.Load(); }";
        Write("Store.cs", "class Store { public int Load() => 1; }");
        Write("branches/Blue Branch/Page.cs", client);

        var search = await TestCli.Run(_directory, ["find", "Load"], 0);
        Assert.That(search, Does.Not.Contain("Page.cs").And.Contain("Store.cs"));
        await TestCli.Run(_directory, ["rename", "Store.Load", "Fetch", "--apply"], 0);
        Assert.That(Read("Store.cs"), Does.Contain("int Fetch()"));
        Assert.That(Read("branches/Blue Branch/Page.cs"), Is.EqualTo(client));

        Write("branches/Blue Branch/Store.cs", "class Store { public int Load() => 2; }");
        await TestCli.Run(_directory, ["rename", "Page.Get", "Run", "--root", checkout, "--apply"], 0);
        Assert.That(Read("branches/Blue Branch/Page.cs"), Does.Contain("int Run("));
    }
}
