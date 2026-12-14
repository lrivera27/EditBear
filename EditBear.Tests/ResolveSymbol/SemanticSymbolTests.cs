using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.ResolveSymbol;

[TestFixture]
public class SemanticSymbolTests
{
    private const string Store = """
        namespace Stock;
        public partial class Store
        {
            public int Load(int id) => id;
            public int Load(string text) => text.Length;
        }
        """;

    private const string Page = """
        using System;
        using Ledger = Stock.Store;
        using static System.Math;
        namespace Screens;
        class Page
        {
            void Draw()
            {
                var store = new Ledger();
                var amount = store.Load(Abs(-1));
                var length = store.Load("abc");
                Func<int, int> reader = store.Load;
                Func<string, int> other = store.Load;
                var label = "Load";
                // store.Load(3)
            }
        }
        """;

    private const string Decoy = "namespace Archive; class Store { int Load(int id) => id; int Run() => Load(1); }";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-symbols-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string Write(string file, string source, Encoding? encoding = null)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source, encoding ?? new UTF8Encoding(false));
        return path;
    }

    [TestCase("Dim Loader As Integer", false)]
    [TestCase("' Store.Load()", false)]
    [TestCase("Store.LOAD()", true)]
    [TestCase("Store.[Load]()", true)]
    [TestCase("Dim member = \"Load\"", true)]
    public async Task Rename_ChecksPossibleVisualBasicReferencesBeforeWriting(string line, bool blocked)
    {
        const string source = "class Store { public static void Load() {} }";
        var store = Write("Store.cs", source);
        var legacy = $"Class Item\nSub Run()\n{line}\nEnd Sub\nEnd Class";
        var file = Write("Item.vb", legacy);

        var output = await TestCli.Run(_directory, ["rename", "Store.Load", "Fetch", "--apply"], blocked ? 1 : 0);

        Assert.That(output.Contains("possible VB reference"), Is.EqualTo(blocked));
        Assert.That(File.ReadAllText(store), Is.EqualTo(blocked ? source : source.Replace("Load", "Fetch")));
        Assert.That(File.ReadAllText(file), Is.EqualTo(legacy));
    }

    [TestCase("A.cs", "Z.cs", "Fix the C# syntax error first")]
    [TestCase("Z.cs", "A.cs", "Unsupported encoding")]
    public async Task ProjectRead_ReportsFirstFailureInSourceOrderAndDoesNotWrite(
        string brokenSource,
        string invalidEncoding,
        string expected)
    {
        Write("Store.cs", Store);
        Write(brokenSource, "class Broken { int Read() => ; }");
        File.WriteAllBytes(Path.Combine(_directory, invalidEncoding), [0xff, 0x80]);

        var output = await TestCli.Run(_directory, ["rename", "Stock.Store.Load(int)", "Fetch", "--apply"], 1);

        Assert.That(output, Does.Contain(expected).And.Contain("A.cs").And.Not.Contain("Z.cs"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Store.cs")), Is.EqualTo(Store));
    }

    [Test]
    public async Task QualifiedLookup_ReportsFilesAndFirstUnresolvedUseInSourceOrder()
    {
        Write("Store.cs", Store);
        Write("Z.cs", "class Z { int Get(dynamic value) => value.Load(1); }");
        Write("A.cs", "class A { int Get(dynamic value) => value.Load(2); }");
        const int count = 24;
        for (var index = count - 1; index >= 0; index--)
        {
            Write($"Page{index:D2}.cs", $"class Page{index} {{ int Get(Stock.Store s) => s.Load({index}); }}");
        }

        var output = await TestCli.Run(_directory, ["callers", "Stock.Store.Load(int)"], 1);

        var calls = output.ReplaceLineEndings("\n").Split('\n').Where(line => line.StartsWith("Call ")).ToList();
        Assert.That(calls, Has.Count.EqualTo(count));
        for (var index = 0; index < count; index++)
        {
            Assert.That(calls[index], Does.StartWith($"Call Page{index:D2}.cs:1"));
        }

        Assert.That(output, Does.Contain("A.cs:1").And.Not.Contain("Z.cs:1"));
    }

    [TestCase("callers", "int", 10, 12)]
    [TestCase("references", "int", 10, 12)]
    [TestCase("callers", "string", 11, 13)]
    [TestCase("references", "string", 11, 13)]
    public async Task QualifiedLookup_FiltersByOwnerOverloadAndUse(
        string command,
        string type,
        int callLine,
        int useLine)
    {
        Write("Store.cs", Store);
        Write("Page.cs", Page);
        Write("Archive.cs", Decoy);

        var output = await TestCli.Run(_directory, [command, $"Stock.Store.Load({type})"], 0);

        Assert.That(output, Does.StartWith($"Call Page.cs:{callLine} in Draw").And.Not.Contain("Archive"));
        var includeGroup = command == "references";
        Assert.That(output.Contains($"  Use {useLine} in Draw"), Is.EqualTo(includeGroup));
        Assert.That(output, Does.Contain($"bound references: {(includeGroup ? 2 : 1)}"));
        Assert.That(output, Does.Not.Contain("abc"));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task Rename_HandlesInferredLocalsAliasesAndMethodGroupsAcrossNamespaces(string mode)
    {
        var store = Write("Store.cs", Store);
        var page = Write("Page.cs", Page, Encoding.Unicode);
        var archive = Write("Archive.cs", Decoy);
        var other = Write("Run.cs", "namespace Stock; partial class Store { int Read(int key) => Load(key + 1); }");

        var output = await TestCli.Run(_directory, ["rename", "Stock.Store.Load(int)", "Fetch", mode], 0);

        var apply = mode == "--apply";
        Assert.That(output, Does.Contain("declarations: 1, call sites: 2, other uses: 1").And.Not.Contain("Archive.cs"));
        Assert.That(output.Contains("Verified 3 written files"), Is.EqualTo(apply));
        var expectedPage = apply ? Page.Replace("Load(Abs", "Fetch(Abs").Replace("reader = store.Load", "reader = store.Fetch") : Page;
        Assert.That(File.ReadAllBytes(page), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(expectedPage))));
        Assert.That(File.ReadAllText(store), Is.EqualTo(apply ? Store.Replace("Load(int", "Fetch(int") : Store));
        Assert.That(File.ReadAllText(other), Does.Contain(apply ? "Fetch(key + 1)" : "Load(key + 1)"));
        Assert.That(File.ReadAllText(archive), Is.EqualTo(Decoy));
    }

    [TestCase("Store.Load(int)", "Archive.Store.Load(int)", "Stock.Store.Load(int)")]
    [TestCase("Stock.Store.Load", "Stock.Store.Load(int)", "Stock.Store.Load(string)")]
    public async Task AmbiguousSelector_SuggestsSpecificDeclarationsAndDoesNotWrite(string selector, string first, string second)
    {
        var store = Write("Store.cs", Store);
        var archive = Write("Archive.cs", Decoy);

        var error = await TestCli.Run(_directory, ["rename", selector, "Fetch", "--apply"], 1);

        Assert.That(error, Does.Contain("Ambiguous").And.Contain(first).And.Contain(second));
        Assert.That(File.ReadAllText(store), Is.EqualTo(Store));
        Assert.That(File.ReadAllText(archive), Is.EqualTo(Decoy));
    }

    [TestCase("IJob.Run")]
    [TestCase("Job.Run")]
    [TestCase("TaskJob.Run")]
    public async Task Rename_FollowsTheSourceContractAndAllItsImplementations(string selector)
    {
        const string source = """
            interface IJob { int Run(int n); }
            class Job : IJob { public virtual int Run(int n) => n; }
            class TaskJob : Job { public override int Run(int n) => base.Run(n); }
            class Other : IJob { int IJob.Run(int n) => n; }
            class Client
            {
                int? Apply(IJob job, TaskJob task) => job?.Run(1) + task.Run(2);
                string GetLabel() => nameof(IJob.Run);
            }
            """;
        var file = Write("Job.cs", source);

        var output = await TestCli.Run(_directory, ["rename", selector, "Process", "--apply"], 0);

        Assert.That(output, Does.Contain("declarations: 4, call sites: 3, other uses: 1"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source.Replace("Run", "Process")));
    }

    [Test]
    public async Task Rename_HandlesGenericExtensionCallsAndEscapedNames()
    {
        const string source = """
            static class Methods { public static T Read<T>(this T value) => value; }
            class Client { int Get() => 5.R\u0065ad() + Methods.@Read<int>(6); }
            """;
        var file = Write("Read.cs", source);

        await TestCli.Run(_directory, ["rename", "Methods.Read(T)", "Fetch", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Is.EqualTo(source.Replace("Read<T>", "Fetch<T>")
            .Replace(@"R\u0065ad()", "Fetch()").Replace("@Read<int>", "Fetch<int>")));
    }

    [TestCase("public int Rank { get; set; }")]
    [TestCase("public int Rank;")]
    public async Task ReferencesAndRename_FollowOnlySelectedMemberReadsAndWrites(string declaration)
    {
        var item = Write("Item.cs", $"class Item {{ {declaration} }}");
        const string source = "class Report { int Rank; int Read() { var x = new Item { Rank = 2 }; return x.Rank + Rank; } }";
        var file = Write("Report.cs", source);

        var output = await TestCli.Run(_directory, ["references", "Item.Rank"], 0);
        Assert.That(output, Does.Contain("Item.Rank bound references: 2"));
        await TestCli.Run(_directory, ["rename", "Item.Rank", "Priority", "--apply"], 0);

        Assert.That(File.ReadAllText(item), Does.Contain("int Priority"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source.Replace("Rank =", "Priority =").Replace("x.Rank", "x.Priority")));
    }

    [TestCase("class Page { int Run(dynamic x) => x.Load(0); }")]
    [TestCase("class Page { int Run(Stock.Store s, dynamic x) => s.Load(x); }")]
    [TestCase("class Page { int Run(Unknown x) => x.Load(0); }")]
    [TestCase("class Page { int Run(Stock.Store s) => s.Load(default); }")]
    [TestCase("class Page { string Label => nameof(Stock.Store.Load); }")]
    [TestCase("#if OTHER\nclass Page { int Run(Stock.Store s) => s.Load(1); }\n#endif")]
    public async Task UncertainBinding_ReportsIncompleteSearchAndPreventsWrites(string source)
    {
        var store = Write("Store.cs", Store);
        var page = Write("Page.cs", Page);
        var other = Write("Other.cs", source);

        var output = await TestCli.Run(_directory, ["callers", "Store.Load(int)"], 1);
        Assert.That(output, Does.Contain("Search incomplete").And.Contain("Call Page.cs:10"));
        await TestCli.Run(_directory, ["rename", "Store.Load(int)", "Fetch", "--apply"], 1);

        Assert.That(File.ReadAllText(store), Is.EqualTo(Store));
        Assert.That(File.ReadAllText(page), Is.EqualTo(Page));
        Assert.That(File.ReadAllText(other), Is.EqualTo(source));
    }

    [Test]
    public async Task Rename_RejectsImplicitlyNamedProjectionBeforeWriting()
    {
        const string source = "class User { public int Id; object Key() => new { Id }; }";
        var file = Write("User.cs", source);

        var error = await TestCli.Run(_directory, ["rename", "User.Id", "Code", "--apply"], 1);

        Assert.That(error, Does.Contain("explicit names"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [TestCase("OrderService")]
    [TestCase("Sales.OrderService")]
    public async Task RenameType_UpdatesDeclarationsAndUsesWithoutChangingAnAliasOrFilename(string selector)
    {
        const string source = """
            namespace Sales;
            partial class OrderService<T>
            {
                static OrderService() { }
                public OrderService(T value) { }
                ~OrderService() { }
            }
            partial class OrderService<T> { }
            """;
        const string client = """
            using OrderService = Sales.OrderService<int>;
            class Client
            {
                OrderService Build() => new OrderService(1);
                Sales.OrderService<string> Create() => new Sales.OrderService<string>("OrderService");
            }
            """;
        var declaration = Write("OrderService.cs", source);
        var page = Write("Client.cs", client);

        var output = await TestCli.Run(_directory, ["rename", selector, "ProcessOrderService", "--apply"], 0);

        Assert.That(output, Does.Contain("declarations: 5").And.Contain("Verified 2 written files"));
        Assert.That(File.ReadAllText(declaration), Is.EqualTo(source.Replace("OrderService", "ProcessOrderService")));
        Assert.That(File.ReadAllText(page), Is.EqualTo(client.Replace("Sales.OrderService", "Sales.ProcessOrderService")));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(2));
    }

    [TestCase("partial void Read();", "partial void Read() { }", "void Run() => Read();")]
    [TestCase("public partial int Read { get; }", "public partial int Read => 1;", "int Run() => Read;")]
    public async Task Rename_UpdatesBothPartialDeclarations(string definition, string implementation, string caller)
    {
        var first = $"partial class Service {{ {definition} {caller} }}";
        var second = $"partial class Service {{ {implementation} }}";
        var file = Write("Reader.cs", first);
        var part = Write("Part.cs", second);

        await TestCli.Run(_directory, ["rename", "Service.Read", "Fetch", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Is.EqualTo(first.Replace("Read", "Fetch")));
        Assert.That(File.ReadAllText(part), Is.EqualTo(second.Replace("Read", "Fetch")));
    }

    [Test]
    public async Task Rename_RefusesACompilingChangeOfReceiverBinding()
    {
        const string source = """
            static class Methods
            {
                public static string Clean(this string text) => text + "!";
                public static string Format() => "hello".Clean();
            }
            """;
        var file = Write("Methods.cs", source);

        var error = await TestCli.Run(_directory, ["rename", "Methods.Clean", "Trim", "--apply"], 1);

        Assert.That(error, Does.Contain("change binding"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [TestCase("class Widget { public void Run() { } } class Widget { }", "Widget.Run")]
    [TestCase("class Widget : Missing { public void Run() { } }", "Widget.Run")]
    [TestCase("class Widget { public void Run() { } } class Service : Widget, Missing { }", "Widget.Run")]
    [TestCase("class Widget : System.IComparable { public int CompareTo(object o) => 1; }", "Widget.CompareTo")]
    [TestCase("class Widget { public int GetEnumerator() => 42; }", "Widget.GetEnumerator")]
    [TestCase("class Widget { public int Run() => 1; }", "Widget.NoSuchMethod")]
    [TestCase("class Widget { public int Run() => 1; }", "Widget.Run(int)")]
    public async Task Rename_RefusesUnsafeOrMissingTargets(string source, string selector)
    {
        var file = Write("Widget.cs", source);

        var output = await TestCli.Run(_directory, ["rename", selector, "Perform", "--apply"], 1);

        Assert.That(output, Is.Not.Empty.And.Not.Contain("Unhandled exception"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [Test]
    public async Task ProjectScope_HonorsRootAndImplicitUsingsWithoutRunningTargets()
    {
        var app = Directory.CreateDirectory(Path.Combine(_directory, "App")).FullName;
        const string project = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
              <Target Name="Build"><Error Text="Must not execute" /></Target>
            </Project>
            """;
        const string source = """
            class Job { public void Run() { } }
            class Client { void Test(List<Job> jobs) { var job = jobs.First(); job.Run(); } }
            """;
        Write("App/Job.csproj", project);
        var inside = Write("App/Job.cs", source);
        var outside = Write("Job.cs", source);
        Directory.CreateDirectory(Path.Combine(app, "obj"));
        var ignored = Write("App/obj/Job.cs", source);

        var output = await TestCli.Run(_directory, ["callers", "Job.Run", "App"], 0);
        Assert.That(output, Does.Contain("Job.Run bound references: 1"));
        await TestCli.Run(_directory, ["rename", "Job.Run", "Process", "--root", "App", "--apply"], 0);

        Assert.That(File.ReadAllText(inside), Is.EqualTo(source.Replace("Run", "Process")));
        Assert.That(File.ReadAllText(outside), Is.EqualTo(source));
        Assert.That(File.ReadAllText(ignored), Is.EqualTo(source));
    }

    [Test]
    public async Task QualifiedLookup_ReportsBrokenTargetDeclarations()
    {
        Write("Service.cs", "using NUnit.Framework; class Widget { public TestAttribute Read() => default; }");

        var output = await TestCli.Run(_directory, ["references", "Widget.Read"], 1);

        Assert.That(output, Does.Contain("Search incomplete").And.Contain("CS0246").And.Contain("--reference Library.dll"));

        var library = typeof(Assert).Assembly.Location;
        var retry = await TestCli.Run(_directory, ["--reference", library, "references", "Widget.Read"], 0);

        Assert.That(retry, Does.Contain("bound references: 0").And.Not.Contain("Search incomplete"));
    }

    [Test]
    public async Task RenameType_IncludesAttributeUsesBoundToConstructors()
    {
        const string source = "[Tag] class Job { } class Tag : System.Attribute { }";
        var file = Write("Job.cs", source);

        await TestCli.Run(_directory, ["rename", "Tag", "Marker", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Is.EqualTo(source.Replace("Tag", "Marker")));
    }

    [Test]
    public async Task References_RecognizesShortAttributeNames()
    {
        const string source = "namespace Labels; [Tag] class Job { } class TagAttribute : System.Attribute { }";
        Write("Job.cs", source);

        var output = await TestCli.Run(_directory, ["references", "Labels.TagAttribute", "Job.cs"], 0);

        Assert.That(output, Does.Contain("Use Job.cs:1").And.Contain("bound references: 1"));
    }

    [Test]
    public async Task Rename_LeavesAnUnrelatedOverloadedNameOfAlone()
    {
        const string other = "class Other { void Read(int id) { } void Read(string text) { } string Id => nameof(Read); }";
        var page = Write("Other.cs", other);
        var source = Write("Service.cs", "class Service { int Read() => 1; }");

        await TestCli.Run(_directory, ["rename", "Service.Read", "Fetch", "--apply"], 0);

        Assert.That(File.ReadAllText(page), Is.EqualTo(other));
        Assert.That(File.ReadAllText(source), Is.EqualTo("class Service { int Fetch() => 1; }"));
    }
}
