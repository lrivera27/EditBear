using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.Refactor.ChangeSignature;

[TestFixture]
public class ChangeSignatureCliTests
{
    private const string Method = "public int Load(int id) => id;";
    private const string Implementation = "class Store : IStore { " + Method + " }";
    private const string Contract = "interface IStore { int Load(int id); }";
    private const string Caller = "class Page { int Run(IStore store) => store.Load(1) + new Store().Load(2); }";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-signature-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string Write(string file, string source)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source, Encoding.Unicode);
        return path;
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Change_UpdatesContractImplementationAndCallsPreservingEncoding(string mode, bool apply)
    {
        var contract = Write("IStore.cs", Contract);
        var implementation = Write("Store.cs", Implementation);
        var caller = Write("Page.cs", Caller);
        var other = Write("Other.cs", "class Other { string Text = \"Load(3)\"; } // Load(4)");
        var before = File.ReadAllBytes(other);

        var output = await TestCli.Run(_directory, ["change-signature", "Store.Load(int)",
            "--add", "bool active", "--argument", "false", mode], 0);

        Assert.That(output, Does.Contain("declarations: 2, call sites: 2"));
        Assert.That(output.Contains("Verified 3 written files"), Is.EqualTo(apply));
        Assert.That(File.ReadAllText(contract), Is.EqualTo(apply ? Contract.Replace("id)", "id, bool active)") : Contract));
        Assert.That(File.ReadAllText(implementation), Is.EqualTo(apply ? Implementation.Replace("id)", "id, bool active)") : Implementation));
        Assert.That(File.ReadAllText(caller), Is.EqualTo(apply ? Caller.Replace("1)", "1, false)").Replace("2)", "2, false)") : Caller));
        Assert.That(File.ReadAllBytes(caller).AsSpan().StartsWith(Encoding.Unicode.GetPreamble()), Is.True);
        Assert.That(File.ReadAllBytes(other), Is.EqualTo(before));
    }

    [TestCase("int size", "5")]
    [TestCase("string label", "\"ready\"")]
    public async Task Change_SupportsStaticCallsAndEmptyParameterLists(string parameter, string value)
    {
        Directory.CreateDirectory(Path.Combine(_directory, "App"));
        var file = Write("App/Job.cs", "class Job { static int Read() => 1; int Run() => Job.Read() + Read(); }");
        Write("Outside.cs", "class Other { int Read() => 2; }");

        await TestCli.Run(_directory, ["change-signature", "Job.Read()", "--add", parameter,
            "--argument", value, "--root", "App", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Is.EqualTo($"class Job {{ static int Read({parameter}) => 1; int Run() => Job.Read({value}) + Read({value}); }}"));
    }

    [TestCase("Public Function Apply(amount As Integer) As Integer\nReturn amount - 2\nEnd Function")]
    [TestCase("Public Sub Save()\nEnd Sub")]
    [TestCase("Private Sub [APPLY]()\nEnd Sub")]
    public async Task Change_IgnoresUnrelatedVisualBasicMethodDeclarations(string member)
    {
        const string discount = "class Discount { public int Apply(int amount) => amount - 2; }";
        const string invoice = "class Invoice { int Total(Discount discount, int subtotal) => discount.Apply(subtotal); }";
        var source = Write("Discount.cs", discount);
        var caller = Write("Invoice.cs", invoice);
        var legacy = Write("LegacyDiscount.vb", $"Public Class LegacyDiscount\n{member}\nEnd Class");
        var before = File.ReadAllBytes(legacy);

        var output = await TestCli.Run(_directory,
            ["change-signature", "Discount.Apply(int)", "--add", "int reduction", "--argument", "5", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 2 written files"));
        Assert.That(File.ReadAllText(source), Is.EqualTo(discount.Replace("amount)", "amount, int reduction)")));
        Assert.That(File.ReadAllText(caller), Is.EqualTo(invoice.Replace("subtotal);", "subtotal, 5);")));
        Assert.That(File.ReadAllBytes(legacy), Is.EqualTo(before));
    }

    [TestCase("class Other { int Run(dynamic obj) => obj.Load(3); }")]
    [TestCase("class Other { int Run(IStore s, int id) => s.Load(ref id); }")]
    [TestCase("class Other { object Run(IStore s) => s.Load; }")]
    [TestCase("class Other { int Read(IStore s) => s.Load(1, 2); }")]
    [TestCase("class Other { int Read<IStore>(IStore s) => s.Load(3); }")]
    [TestCase("using IStore = Remote.IStore; class Other { int Run(IStore s) => s.Load(3); }")]
    [TestCase("class Other { int Run(IStore s) => s.Load(3);", "Broken.cs")]
    [TestCase("#if DEBUG\nclass Other { int Run(IStore s) => s.Load(3); }\n#endif")]
    [TestCase("class Other { int Run(IStore s) => s.Load(\"other\"); }")]
    [TestCase("abstract class Different : IStore {}")]
    [TestCase("class Other { int Run(dynamic s) => s.Lo\u200cad(42); }")]
    [TestCase("Return store.LOAD(42)", "Legacy.vb")]
    [TestCase("Class Other\nSub Run()\nstore.LOAD(42)\nEnd Sub\nEnd Class", "Legacy.vb")]
    [TestCase("Class Other\nSub Load()\nstore.LOAD(42)\nEnd Sub\nEnd Class", "Legacy.vb")]
    [TestCase("Class Other\nSub Load() : store.Load(1) : End Sub\nEnd Class", "Legacy.vb")]
    [TestCase("Class Other\nSub Load()\nDim f = AddressOf store.Load\nEnd Sub\nEnd Class", "Legacy.vb")]
    [TestCase("Class Other\nSub Load()\nDim s = \"Load\"\nEnd Sub\nEnd Class", "Legacy.vb")]
    [TestCase("Class Other\nOverrides Sub Load()\nEnd Sub\nEnd Class", "Legacy.vb")]
    [TestCase("Class Other\nSub Load() Implements IStore.Load\nEnd Sub\nEnd Class", "Legacy.vb")]
    public async Task Change_RefusesAmbiguityBeforeWritingAnyFile(string source, string file = "Other.cs")
    {
        var contract = Write("IStore.cs", Contract);
        var implementation = Write("Store.cs", Implementation);
        var caller = Write("Page.cs", Caller);
        var other = Write(file, source);

        await TestCli.Run(_directory, ["change-signature", "Store.Load(int)",
            "--add", "bool active", "--argument", "true", "--apply"], 1);

        Assert.That(File.ReadAllText(contract), Is.EqualTo(Contract));
        Assert.That(File.ReadAllText(implementation), Is.EqualTo(Implementation));
        Assert.That(File.ReadAllText(caller), Is.EqualTo(Caller));
        Assert.That(File.ReadAllText(other), Is.EqualTo(source));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Change_UpdatesOnlyTheSelectedPrimitiveOverloadAndItsCalls(string mode, bool apply)
    {
        const string service = "class Service { public int Load(int id) => id; public int Load(string id) => id.Length; }";
        const string client = "class Client { int Read(Service s, string name) => s.Load(3) + s.Load(name) + s.Load(\"x\"); }";
        var source = Write("Service.cs", service);
        var caller = Write("Client.cs", client);

        var output = await TestCli.Run(_directory,
            ["change-signature", "Service.Load(int)", "--add", "bool active", "--argument", "true", mode], 0);

        Assert.That(output, Does.Contain("declarations: 1, call sites: 1"));
        Assert.That(File.ReadAllText(source), Is.EqualTo(apply ? service.Replace("int id)", "int id, bool active)") : service));
        Assert.That(File.ReadAllText(caller), Is.EqualTo(apply ? client.Replace("Load(3)", "Load(3, true)") : client));
    }

    [TestCase("rename")]
    [TestCase("change-calls")]
    public async Task ExplicitOverload_LeavesStringCallsAlone(string operation)
    {
        const string source = "class Store { int Load(int id) => id; int Load(string text) => 0; int Run() => Load(3) + Load(\"3\"); }";
        var path = Write("Store.cs", source);
        var rename = operation == "rename";
        var options = rename ? new List<string> { "Fetch" } : ["--argument", "1", "--replace", "3", "4"];

        await TestCli.Run(_directory, [operation, "Store.Load(int)", .. options, "--apply"], 0);

        var expected = rename
            ? source.Replace("Load(int", "Fetch(int").Replace("Load(3)", "Fetch(3)")
            : source.Replace("Load(3)", "Load(4)");
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("default")]
    public async Task Change_RefusesUnresolvedOverloadCalls(string argument)
    {
        var source = $"class Store {{ {Method} public int Load(string s) => 1; int Run(int value) => Load(1) + Load({argument}); }}";
        var path = Write("Store.cs", source);

        await TestCli.Run(_directory, ["change-signature", "Store.Load(int)", "--add", "bool active", "--argument", "true", "--apply"], 1);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("public int Load(int x) => x; public int Load(int x, bool flag) => 2;", "Store.Load(int)")]
    [TestCase("public int Load(int x = 0) => x;", "Store.Load(int)")]
    [TestCase("public static void Load(__arglist) { }", "Store.Load(__arglist)")]
    [TestCase("public int GetEnumerator() => 5;", "Store.GetEnumerator()")]
    [TestCase("public bool Equals(int x) => true; bool Test() => Equals(\"a\");", "Store.Equals(int)")]
    [TestCase("private bool active; public int Load(int x) => active ? 1 : x;", "Store.Load(int)")]
    public async Task Change_RejectsUnsafeDeclarations(string members, string selector)
    {
        var source = $"class Store {{ {members} }}";
        var path = Write("Store.cs", source);

        await TestCli.Run(_directory, ["change-signature", selector,
            "--add", "bool active", "--argument", "true", "--apply"], 1);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("Store.Load(int)", "bool id\u200c", "true")]
    [TestCase("Store.Load", "bool active", "true")]
    [TestCase("Store.Load(long)", "bool active", "true")]
    [TestCase("Store.Load(int)", "bool id", "true")]
    [TestCase("Store.Load(int)", "bool active", "Check()")]
    [TestCase("Store.Load(int)", "int active", "false")]
    [TestCase("Store.Load(int)", "bool active", "true, false")]
    [TestCase("Store.Load(int)", "bool active", "true); Delete(")]
    public async Task Change_RejectsInvalidRequest(string selector, string parameter, string argument)
    {
        var source = $"class Store {{ {Method} }}";
        var file = Write("Store.cs", source);

        await TestCli.Run(_directory, ["change-signature", selector, "--add", parameter, "--argument", argument, "--apply"], 1);

        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [TestCase("int Load(int x) => x;", "int Load(int x) => x;")]
    [TestCase("int Get(IStore s) => s.Load(id: 3);", "int Get(IStore s) => s.Load(id: 3, active: true);")]
    [TestCase("int? Get(IStore s) => s?.Load(3);", "int? Get(IStore s) => s?.Load(3, true);")]
    [TestCase("string Name = nameof(IStore.Load);", "string Name = nameof(IStore.Load);")]
    public async Task Change_BindsCallsUsingTheDeclaredContract(string member, string expected)
    {
        Write("Store.cs", Implementation);
        Write("IStore.cs", Contract);
        var file = Write("Other.cs", $"class Other {{ {member} }}");

        await TestCli.Run(_directory, ["change-signature", "Store.Load(int)", "--add", "bool active", "--argument", "true", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Is.EqualTo($"class Other {{ {expected} }}"));
    }

    [TestCase("value + 1", "value + 1, true")]
    [TestCase("null", "null")]
    public async Task Change_BindsExpressionOverloads(string argument, string expected)
    {
        var source = $"class Store {{ {Method} public int Load(string s) => 1; int Run(int value) => Load(1) + Load({argument}); }}";
        var file = Write("Store.cs", source);

        await TestCli.Run(_directory, ["change-signature", "Store.Load(int)", "--add", "bool active", "--argument", "true", "--apply"], 0);

        Assert.That(File.ReadAllText(file), Does.Contain($"Load(1, true) + Load({expected});"));
    }
}
