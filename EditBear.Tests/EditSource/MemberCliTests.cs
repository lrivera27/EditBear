using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class MemberCliTests
{
    private const string Empty = "class Order {}";
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-members-").FullName;
        _path = Path.Combine(_directory, "Order.cs");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Next_ComposesChangesInOrderAndReportsEachFileOnce(string mode, bool apply)
    {
        const string source = "class Order\n{\n    int Price() => 25;\n}";
        const string legacy = "Public Class Legacy\nEnd Class";
        var other = Path.Combine(_directory, "Legacy.vb");
        File.WriteAllText(_path, source);
        File.WriteAllText(other, legacy);

        var output = await TestCli.Run(_directory,
            ["edit", "*.cs", "Legacy.vb", "--properties", "int Rank", "string Title",
                "--next", "./Order.cs", "--in", "Price", "--replace", "25", "30",
                "--next", "Order.cs", "--replace", "30", "40", mode], 0);

        var label = apply ? "Changed" : "Would change";
        var summary = apply ? "Verified 2 written files against the plan.\n" : string.Empty;
        Assert.That(output.ReplaceLineEndings("\n"), Is.EqualTo($"{label} Order.cs\n{label} Legacy.vb\n{summary}"));
        var order = File.ReadAllText(_path);
        var vb = File.ReadAllText(other);
        if (!apply)
        {
            Assert.That(order, Is.EqualTo(source));
            Assert.That(vb, Is.EqualTo(legacy));
            return;
        }

        Assert.That(order, Does.Contain("Price() => 40").And.Contain("int Rank").And.Contain("string Title"));
        Assert.That(vb, Does.Contain("Rank As Integer").And.Contain("Title As String"));
    }

    [Test]
    public async Task Next_InvalidFollowupLeavesAllSharedTargetsUntouched()
    {
        var other = Path.Combine(_directory, "Other.cs");
        File.WriteAllText(_path, Empty);
        File.WriteAllText(other, "class Other {}");

        var output = await TestCli.Run(_directory,
            ["edit", "*.cs", "--property", "int Rank", "--next", "Order.cs", "--property", "int Rank", "--apply"], 1);

        Assert.That(output, Does.Contain("Change 2").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Empty));
        Assert.That(File.ReadAllText(other), Is.EqualTo("class Other {}"));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task AddMembers_PreservesCommentsIndentationAndNewlines(string mode, bool apply)
    {
        const string source = "namespace Shop;\r\nclass Order\r\n{\r\n\tint Count; // keep\r\n} // end";
        File.WriteAllText(_path, source);

        var output = await TestCli.Run(_directory,
            ["edit", "Order.cs", "--properties", "int Id", "string Name", "--property", "decimal Total",
             "--add-method", "public bool Ready()\n{\n\treturn Count > 0;\n}", mode], 0);

        const string expected = "\tpublic int Id { get; set; }\r\n\tpublic string Name { get; set; }\r\n" +
            "\tpublic decimal Total { get; set; }\r\n\tpublic bool Ready()\r\n\t{\r\n\t\treturn Count > 0;\r\n\t}\r\n";
        Assert.That(File.ReadAllText(_path), Is.EqualTo(apply ? source.Replace("} // end", expected + "} // end") : source));
        Assert.That(output, Does.Contain(apply ? "Verified" : "Would change"));
    }

    [TestCase("", "")]
    [TestCase("\r\n", "")]
    [TestCase("\r\n", "\r\n")]
    public async Task AddMethod_FollowsExistingMemberSpacing(string separator, string trailing)
    {
        const string head = "class Order\r\n{\r\n\tvoid First() {}\r\n";
        const string last = "\t/// Last method\r\n\tvoid Last() {} // end\r\n";
        const string added = "\t[Test]\r\n\tvoid Added() {}\r\n";
        var members = head + separator + last;
        File.WriteAllText(_path, members + trailing + "}");

        await TestCli.Run(_directory, ["edit", _path, "--add-method", "[Test]\nvoid Added() {}", "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(members + separator + added + "}"));
    }

    [TestCase("--before", "First", 0)]
    [TestCase("--after", "First", 1)]
    [TestCase("--before", "Last", 1)]
    [TestCase("--after", "Last", 2)]
    public async Task MoveMethod_PreservesBlankLinesAndAttachedComments(
        string placement,
        string anchor,
        int index)
    {
        var members = new List<string>
        {
            "    /// First method\n    void First() {} // first",
            "    // Last method\n    void Last() {} // last",
        };
        var source = Path.Combine(_directory, "Other.cs");
        File.WriteAllText(source, "class Other { void Moved() {} }");
        File.WriteAllText(_path, "class Order\n{\n" + string.Join("\n\n", members) + "\n}");

        await TestCli.Run(_directory, ["move-method", source, "Moved", _path, placement, anchor, "--apply"], 0);

        members.Insert(index, "    void Moved() {}");
        Assert.That(File.ReadAllText(_path), Is.EqualTo("class Order\n{\n" + string.Join("\n\n", members) + "\n}"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task AddDependency_MatchesConstructorXmlOrderAndKeepsLineEndings(bool first)
    {
        const string doc = "    /// <param name=\"id\">Order ID.</param>\r\n";
        const string added = "    /// <param name=\"store\"></param>\r\n";
        const string source = "interface IStore {}\r\nclass Order\r\n{\r\n    /// <summary>Build.</summary>\r\n"
            + doc + "    public Order(\r\n        int id)\r\n    {\r\n    }\r\n}";
        File.WriteAllText(_path, source);
        var command = new List<string> { "edit", "Order.cs", "--add-dependency", "IStore" };
        if (first)
        {
            command.AddRange(["--position", "1"]);
        }

        await TestCli.Run(_directory, [.. command, "--apply"], 0);

        var parameters = first ? "IStore store,\r\n        int id" : "int id, IStore store";
        var expected = source.Replace("    /// <summary>", "    private readonly IStore _store;\r\n    /// <summary>")
            .Replace(doc, first ? added + doc : doc + added)
            .Replace("int id", parameters)
            .Replace("    }\r\n}", "        _store = store;\r\n    }\r\n}");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(expected));
    }

    [TestCase("/// <summary>Use <paramref name=\"id\"/>.</summary>", false)]
    [TestCase("/// <param name=\"id\" />", true)]
    public async Task AddDependency_OnlyExtendsActualParameterDocumentation(string comment, bool documented)
    {
        var source = $"interface IStore {{}} class Order\n{{\n    {comment}\n    public Order(int id) {{}}\n}}";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Order.cs", "--add-dependency", "IStore", "--position", "1", "--apply"], 0);

        var updated = File.ReadAllText(_path);
        Assert.That(updated, Does.Contain(comment));
        Assert.That(updated.Contains("<param name=\"store\">"), Is.EqualTo(documented));
    }

    [Test]
    public async Task AddDependency_InvalidPositionReportsTheAllowedRangeOnce()
    {
        File.WriteAllText(_path, Empty);

        var error = await TestCli.Run(_directory, ["edit", "Order.cs", "--add-dependency", "IStore", "--position", "2", "--apply"], 1);

        Assert.That(error, Does.Contain("--position from 1 through 1").And.Not.Contain("in ''"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Empty));
    }

    [Test]
    public async Task AddDependency_ClassOnlyPositionDoesNotBreakACaller()
    {
        const string source = "interface IStore {} class Order { public Order(int id) {} }";
        const string caller = "class Factory { Order Create() => new Order(1); }";
        var other = Path.Combine(_directory, "Factory.cs");
        File.WriteAllText(_path, source);
        File.WriteAllText(other, caller);

        await TestCli.Run(_directory, ["edit", "Order.cs", "--add-dependency", "IStore", "--position", "1", "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
        Assert.That(File.ReadAllText(other), Is.EqualTo(caller));
    }

    [TestCase("--add-dependency", "IOrderRepository", "orderRepository")]
    [TestCase("--add-dependency", "Clock", "clock")]
    [TestCase("--inject", "Clock", "clock")]
    public async Task AddDependency_CreatesAConstructorAndAssignsTheField(string option, string type, string name)
    {
        File.WriteAllText(_path, Empty);

        await TestCli.Run(_directory, ["edit", "Order.cs", option, type, "--apply"], 0);

        var expected = $"class Order {{\n    private readonly {type} _{name};\n\n    public Order({type} {name})\n" +
            $"    {{\n        _{name} = {name};\n    }}\n}}";
        Assert.That(File.ReadAllText(_path), Is.EqualTo(expected));
    }

    [TestCase("", "")]
    [TestCase("int id", "int id, ")]
    public async Task AddDependency_ExtendsOneConstructorBeforeAnEarlyReturn(string parameters, string prefix)
    {
        var source = $"class Order\n{{\n    // keep\n    public Order({parameters})\n    {{\n        return;\n    }}\n}}";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Order.cs", "--add-dependency", "IStore", "--apply"], 0);

        var expected = source.Replace("    // keep", "    private readonly IStore _store;\n    // keep")
            .Replace($"Order({parameters})", $"Order({prefix}IStore store)")
            .Replace("        return;", "        _store = store;\n        return;");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(expected));
    }

    [TestCase(Empty, "--add-method", "int First() => 1; int Second() => 2;")]
    [TestCase(Empty, "--add-method", "string Name() => @\"A\nB\";")]
    [TestCase(Empty, "--add-method", "int Broken();")]
    [TestCase("class Order { int ID, Count; }", "--add-method", "int Count() => 1;")]
    [TestCase("using static Settings; class Order { int Total() => Rate * 2; }", "--property", "int Rate")]
    [TestCase("class Order : Parent { int Total() => @Rate * 2; }", "--property", "int Rate")]
    [TestCase("using static Settings; class Order { int Due() => GetFee(100); }", "--add-method", "int GetFee(int x) => 0;")]
    [TestCase(Empty, "--property", "string Name =")]
    [TestCase(Empty, "--property", "string Name = @\"A\nB\"")]
    [TestCase(Empty, "--property", "int Id = 0; public int Other { get; set; } = 1")]
    [TestCase("class Order { int @Id => 1; }", "--property", "int Id")]
    [TestCase("class Order {} class Other {}", "--property", "int Id")]
    [TestCase("partial class Order {}", "--property", "int Id")]
    [TestCase("#nullable enable\nclass Order {}", "--property", "int Id")]
    [TestCase(Empty, "--property", "int Id; public int Other")]
    [TestCase(Empty, "--property", "int Order")]
    [TestCase("class Order<T> {}", "--property", "int T")]
    [TestCase(Empty, "--add-dependency", "IStore; int ExtraField")]
    [TestCase("class Order(int id) {}", "--add-dependency", "IStore")]
    [TestCase("class Order { Order() {} Order(int id) {} }", "--add-dependency", "IStore")]
    [TestCase("class Order { Order(int store) {} }", "--add-dependency", "IStore")]
    [TestCase("class Order { Order(int id = 3) {} }", "--add-dependency", "IStore")]
    [TestCase("class Order { Order(IStore existing) {} }", "--add-dependency", "IStore")]
    [TestCase("class Order { Order(params int[] values) {} }", "--add-dependency", "IStore")]
    [TestCase("class Order { IStore _store; }", "--add-dependency", "IStore")]
    public async Task InvalidMember_PreventsAllWrites(string source, string operation, string value)
    {
        var first = Path.Combine(_directory, "First.cs");
        File.WriteAllText(first, "class First {}");
        File.WriteAllText(_path, source);

        var output = await TestCli.Run(_directory,
            ["edit", "First.cs", "--property", "int Id", "--next", "Order.cs", operation, value, "--apply"], 1);

        Assert.That(output, Is.Not.Empty.And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("class First {}"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("Order.cs", "class Order {\n    void Get() { Work(); }\n}", "void Run() {}")]
    [TestCase("Order.vb", "Class Order\n    Sub Fetch()\n        Work()\n    End Sub\nEnd Class", "Sub Run()\nEnd Sub")]
    public async Task AddMethod_ExplainsCallOrderAndAcceptsTheReorderedEdit(string file, string source, string method)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_directory,
            ["edit", file, "--replace", "Work()", "Run()", "--add-method", method, "--apply"], 1);

        Assert.That(error, Does.Contain("call").IgnoreCase);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));

        await TestCli.Run(_directory,
            ["edit", file, "--add-method", method, "--replace", "Work()", "Run()", "--apply"], 0);

        Assert.That(File.ReadAllText(path).Split("Run()"), Has.Length.EqualTo(3));
    }
}
