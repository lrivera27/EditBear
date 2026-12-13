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
}
