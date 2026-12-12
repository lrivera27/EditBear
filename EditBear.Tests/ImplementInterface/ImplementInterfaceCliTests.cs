using NUnit.Framework;

namespace EditBear.Tests.ImplementInterface;

[TestFixture]
public class ImplementInterfaceCliTests
{
    private string _directory = string.Empty;
    private string _contract = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-implement-").FullName;
        _contract = Path.Combine(_directory, "IItem.cs");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public async Task MixedProperties_GenerateOrderedConstructorAndPreserveContract()
    {
        const string source = "namespace Store.Contracts; public interface IItem { int Class { get; } string Name { get; set; } }";
        File.WriteAllText(_contract, source);
        var arguments = new List<string> { "implement", "IItem.cs", "Item.cs", "Old/Legacy.vb", "--preview" };
        var preview = await TestCli.Run(_directory, arguments, 0);
        Assert.That(preview, Does.Contain("Would change Item.cs"));
        Assert.That(Directory.GetFileSystemEntries(_directory), Is.EquivalentTo(new List<string> { _contract }));

        arguments[^1] = "--apply";
        await TestCli.Run(_directory, arguments, 0);
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(source));
        var cs = File.ReadAllText(Path.Combine(_directory, "Item.cs"));
        Assert.That(cs, Does.Contain("public class Item : IItem"));
        Assert.That(cs, Does.Contain("public int Class { get; }"));
        Assert.That(cs, Does.Contain("public string Name { get; set; }"));
        Assert.That(cs, Does.Contain("int @class,\n        string name)"));
        Assert.That(cs, Does.Contain("this.Class = @class;"));

        var vb = File.ReadAllText(Path.Combine(_directory, "Old/Legacy.vb"));
        Assert.That(vb, Does.Contain("Namespace Global.[Store].[Contracts]"));
        Assert.That(vb, Does.Contain("ReadOnly Property [Class] As Integer Implements [IItem].[Class]"));
        Assert.That(vb, Does.Contain("Property [Name] As String Implements [IItem].[Name]"));
        Assert.That(vb, Does.Contain("Me.[Name] = [name]"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task WritableProperties_UseDefaultsUnlessConstructorRequested(bool constructor)
    {
        File.WriteAllText(_contract, "namespace Store { public interface IItem { string Name { get; set; } } }");
        var arguments = new List<string> { "implement", "IItem.cs", "Item.cs", "Legacy.vb" };
        if (constructor)
        {
            arguments.Add("--constructor");
        }

        arguments.Add("--apply");
        await TestCli.Run(_directory, arguments, 0);
        var cs = File.ReadAllText(Path.Combine(_directory, "Item.cs"));
        var vb = File.ReadAllText(Path.Combine(_directory, "Legacy.vb"));
        Assert.That(cs.Contains("public Item("), Is.EqualTo(constructor));
        Assert.That(vb.Contains("Public Sub New("), Is.EqualTo(constructor));
        Assert.That(cs.Contains(" = string.Empty;"), Is.EqualTo(!constructor));
        Assert.That(vb.Contains(" = String.Empty"), Is.EqualTo(!constructor));
    }

    [TestCase(false, 0)]
    [TestCase(true, 4)]
    public async Task Verify_ReportsOnlyMatchingOutputs(bool constructor, int assignments)
    {
        File.WriteAllText(_contract, "namespace Store; public interface IItem { int Id { get; set; } string Name { get; set; } }");
        var arguments = new List<string> { "implement", "IItem.cs", "Item.cs", "Legacy.vb" };
        if (constructor)
        {
            arguments.Add("--constructor");
        }

        var report = $"Exact match for 2 files, 4 properties, {assignments} constructor assignments. Build and tests not run.";
        var applied = await TestCli.Run(_directory, [.. arguments, "--apply", "--verify"], 0);
        Assert.That(applied, Does.Contain("Changed Item.cs").And.Contain(report));
        var checkedAgain = await TestCli.Run(_directory, [.. arguments, "--verify"], 0);
        Assert.That(checkedAgain.Trim(), Is.EqualTo(report));

        var conflict = await TestCli.Run(_directory, [.. arguments, "--apply", "--verify"], 1);
        Assert.That(conflict, Does.Contain("already exists").And.Not.Contain("Exact match"));
    }

    [TestCase("Item.cs", "    public int Id { get; }\n", "")]
    [TestCase("Item.cs", "this.Id = id;", "this.Id = count;")]
    [TestCase("Legacy.vb", "        Public ReadOnly Property [Id] As Integer Implements [IItem].[Id]\n", "")]
    [TestCase("Legacy.vb", "Me.[Id] = [id]", "Me.[Id] = [count]")]
    [TestCase("IItem.cs", "int Count", "long Count")]
    public async Task Verify_DetectsDriftWithoutRepairingIt(string file, string before, string after)
    {
        File.WriteAllText(_contract, "namespace Store; public interface IItem { int Id { get; } int Count { get; } }");
        var arguments = new List<string> { "implement", "IItem.cs", "Item.cs", "Legacy.vb" };
        await TestCli.Run(_directory, [.. arguments, "--apply", "--verify"], 0);
        var path = Path.Combine(_directory, file);
        var original = File.ReadAllText(path);
        var changed = original.Replace(before, after);
        Assert.That(changed, Is.Not.EqualTo(original));
        File.WriteAllText(path, changed);

        var output = await TestCli.Run(_directory, [.. arguments, "--verify"], 1);
        Assert.That(output, Does.Contain("differs").And.Not.Contain("Exact match"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(changed));
    }

    [TestCase("--verify")]
    [TestCase("--preview", "--verify")]
    [TestCase("--verify", "--apply")]
    public async Task MissingOutputOrInvalidFlags_NeverCreateFiles(string first, string second = "")
    {
        File.WriteAllText(_contract, "namespace Store; public interface IItem { int Id { get; } }");
        var arguments = new List<string> { "implement", "IItem.cs", "New/Item.cs", first };
        if (second.Length > 0)
        {
            arguments.Add(second);
        }

        var output = await TestCli.Run(_directory, arguments, 1);
        Assert.That(output, Does.Not.Contain("Exact match"));
        Assert.That(Directory.GetFileSystemEntries(_directory), Is.EquivalentTo(new List<string> { _contract }));
    }

    [TestCase("void Change();")]
    [TestCase("int Id { get; init; }")]
    [TestCase("int Id => 1;")]
    [TestCase("int Id { get => 1; }")]
    [TestCase("int Id { get; } int ID { get; }")]
    [TestCase("int? Id { get; }")]
    [TestCase("int Id { get; ")]
    [TestCase("static abstract int Id { get; }")]
    public async Task UnsupportedContract_LeavesAllOutputsAbsent(string member)
    {
        File.WriteAllText(_contract, $"namespace Store; public interface IItem {{ {member} }}");
        await TestCli.Run(_directory, ["implement", "IItem.cs", "Item.cs", "Legacy.vb", "--apply"], 1);
        Assert.That(Directory.GetFileSystemEntries(_directory), Is.EquivalentTo(new List<string> { _contract }));
    }

    [TestCase("Existing.vb")]
    [TestCase("Item.vb")]
    [TestCase("Id.vb")]
    [TestCase("Other.txt")]
    [TestCase("Item.cs/Nested.vb")]
    public async Task InvalidSecondDestination_PreventsFirstWrite(string destination)
    {
        File.WriteAllText(_contract, "namespace Store; public interface IItem { int Id { get; } }");
        var existing = Path.Combine(_directory, "Existing.vb");
        File.WriteAllText(existing, "preserve");
        await TestCli.Run(_directory, ["implement", "IItem.cs", "Item.cs", destination, "--apply"], 1);
        Assert.That(File.ReadAllText(existing), Is.EqualTo("preserve"));
        Assert.That(Directory.GetFileSystemEntries(_directory), Is.EquivalentTo(new List<string> { _contract, existing }));
    }
}
