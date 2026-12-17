using NUnit.Framework;

namespace EditBear.Tests;

[TestFixture]
public class PropertyWorkflowTests
{
    private const string Model = "namespace Store; public class Model { public int Id { get; set; } }";
    private const string Dto = "namespace Store; public class Dto { public int Id { get; set; } }";
    private const string Map = "namespace Store; class Map { Dto Convert(Model item) => new Dto { Id = item.Id }; }";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-properties-").FullName;
        Write("Model.cs", Model);
        Write("Dto.cs", Dto);
        Write("Map.cs", Map);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase(",")]
    [TestCase("")]
    public async Task Propagate_MapsSeveralPropertiesWithTargetSpecificExpressions(string comma)
    {
        var reverse = $$"""
            namespace Store;
            class Reverse
            {
                Model Read(object other) => new Model { Id = 0 };
                Model Read(Dto input) => new Model
                {
                    Id = input.Id{{comma}} // key
                };
            }
            """.ReplaceLineEndings("\r\n");
        Write("Reverse.cs", reverse);
        Write("Parent.cs", "namespace Store; public class Parent {}");
        var arguments = new List<string>
        {
            "--summary", "propagate", "Model.cs", "Dto.cs", "--properties", "string Key = string.Empty", "int? Rank",
            "Parent? Owner", "--map", "Map.cs", "Reverse.cs", "--set", "Model.Key", "value.Trim()",
            "--set", "Model.Rank", "value > 0 ? value : null",
        };

        var preview = await TestCli.Run(_root, [.. arguments, "--preview"], 0);
        Assert.That(preview, Does.Contain("Would change Reverse.cs").And.Not.Contain("Verified"));
        AssertOriginals();
        Assert.That(Read("Reverse.cs"), Is.EqualTo(reverse));

        var result = await TestCli.Run(_root, [.. arguments, "--apply"], 0);
        Assert.That(result, Does.Contain("Verified 4 files").And.Contain("3 properties"));
        Assert.That(Read("Model.cs"), Does.Contain("public string Key { get; set; } = string.Empty;"));
        Assert.That(Read("Dto.cs"), Does.Contain("public Parent? Owner { get; set; }"));
        Assert.That(Read("Map.cs"), Is.EqualTo(Map.Replace("Id = item.Id",
            "Id = item.Id, Key = item.Key, Rank = item.Rank, Owner = item.Owner")));
        var assignments = "Id = input.Id, // key\r\n        Key = input.Key.Trim(),\r\n"
            + "        Rank = input.Rank > 0 ? input.Rank : null,\r\n        Owner = input.Owner" + comma;
        Assert.That(Read("Reverse.cs"), Is.EqualTo(reverse.Replace("Id = input.Id" + comma + " // key", assignments)));
    }

    [TestCase("Model.Key", "value.Trim()")]
    [TestCase("Dto.Unknown", "value")]
    [TestCase("Dto.Key", "value.Missing()")]
    [TestCase("Dto.Key", "value +")]
    [TestCase("Dto.Key", "value, Id = 2")]
    [TestCase("Dto.Key", "value => value")]
    [TestCase("Dto.Key", "unrelated")]
    [TestCase("Dto.Key", "value /* comment */")]
    public async Task Propagate_RejectsUnusableTransformsBeforeWriting(string target, string expression)
    {
        var arguments = new List<string>
        {
            "propagate", "Model.cs", "Dto.cs", "--properties", "string Key = string.Empty", "int? Rank",
            "--map", "Map.cs", "--set", target, expression,
        };

        await TestCli.Run(_root, [.. arguments, "--preview"], 1);
        await TestCli.Run(_root, [.. arguments, "--apply"], 1);
        AssertOriginals();
    }

    [TestCase("--set", "Dto.Id", "value")]
    [TestCase("--set", "Dto.Key", "value", "--set", "Dto.Key", "value")]
    [TestCase("--set", "Dto.Key")]
    [TestCase("--unknown")]
    public async Task Propagate_RejectsInvalidOptionsBeforeWriting(params string[] tail)
    {
        var arguments = new List<string> { "propagate", "Model.cs", "Dto.cs", "--properties", "int Key", "--map", "Map.cs" };

        await TestCli.Run(_root, [.. arguments, .. tail, "--apply"], 1);

        AssertOriginals();
    }

    [TestCase(",", "string Title", "")]
    [TestCase("", "string Title = string.Empty", " = string.Empty;")]
    public async Task Propagate_UpdatesBothDirectionsAndPreservesOtherText(string trailingComma, string declaration, string initial)
    {
        var reverse = """
            namespace Store;
            class Reverse
            {
                // new Model { Id = dto.Id }
                Model Convert(Dto dto)
                {
                    return new Model
                    {
                        Id = dto.Id, // Keep the key
                    };
                }
            }
            """.ReplaceLineEndings("\r\n").Replace("dto.Id,", "dto.Id" + trailingComma);
        Write("Reverse.cs", reverse);
        var arguments = new List<string> { "propagate", declaration, "Model.cs", "Dto.cs", "--map", "Map.cs", "Reverse.cs" };
        var preview = await TestCli.Run(_root, [.. arguments, "--preview"], 0);
        Assert.That(preview, Does.Contain("Would change Reverse.cs"));
        AssertOriginals();
        Assert.That(Read("Reverse.cs"), Is.EqualTo(reverse));

        var result = await TestCli.Run(_root, [.. arguments, "--apply"], 0);
        Assert.That(result, Does.Contain("Verified 4 written files"));
        var property = "public string Title { get; set; }" + initial + "\n";
        Assert.That(Read("Model.cs"), Does.Contain(property));
        Assert.That(Read("Dto.cs"), Does.Contain(property));
        Assert.That(Read("Map.cs"), Is.EqualTo(Map.Replace("Id = item.Id", "Id = item.Id, Title = item.Title")));
        var expected = reverse.Replace("Id = dto.Id" + trailingComma + " // Keep the key",
            "Id = dto.Id, // Keep the key\r\n            Title = dto.Title" + trailingComma);
        Assert.That(Read("Reverse.cs"), Is.EqualTo(expected));
    }

    [TestCase("Dto Convert(Model item) => new Dto { Id = item.Id, Title = item.Title };")]
    [TestCase("Dto Convert(Model item) => new Dto { Id = other.Id };")]
    [TestCase("Dto Convert(Model item) => new Dto { Id = item.Id + 1 };")]
    [TestCase("Dto Convert(Model item, Model other) => new Dto { Id = item.Id };")]
    [TestCase("Dto Convert(Other item) => new Dto { Id = item.Id };")]
    [TestCase("string Decoy = \"new Dto { Id = item.Id }\";")]
    public async Task Propagate_UnresolvedMappingPreventsAllWrites(string member)
    {
        var other = $"namespace Store; class OtherMap {{ {member} }}";
        Write("OtherMap.cs", other);
        await TestCli.Run(_root, ["propagate", "int Title", "Model.cs", "Dto.cs", "--map", "Map.cs", "OtherMap.cs", "--apply"], 1);
        AssertOriginals();
        Assert.That(Read("OtherMap.cs"), Is.EqualTo(other));
    }

    [Test]
    public async Task ExtractInterface_PreservesClassAndGeneratesReusableContract()
    {
        const string source = "namespace Store; public sealed class Model { public int Id { get; } public string Title { get; set; } = string.Empty; private int Hidden { get; set; } }";
        Write("Model.cs", source);
        var preview = await TestCli.Run(_root, ["extract-interface", "Model.cs", "IModel.cs", "--preview"], 0);
        Assert.That(preview, Does.Contain("Would change IModel.cs"));
        Assert.That(Read("Model.cs"), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_root, "IModel.cs")), Is.False);

        var result = await TestCli.Run(_root, ["extract-interface", "Model.cs", "IModel.cs", "--apply"], 0);
        Assert.That(result, Does.Contain("Verified 2 written files"));
        Assert.That(Read("Model.cs"), Is.EqualTo(source.Replace("class Model", "class Model : IModel")));
        Assert.That(Read("IModel.cs"), Is.EqualTo("namespace Store;\n\npublic interface IModel\n{\n    int Id { get; }\n    string Title { get; set; }\n}\n"));
        await TestCli.Run(_root, ["implement", "IModel.cs", "Copy.cs", "Legacy.vb", "--apply"], 0);
        Assert.That(Read("Legacy.vb"), Does.Contain("Implements [IModel].[Title]"));
    }

    [TestCase("int Id => 42;", "int Id { get; }")]
    [TestCase("int Id { get; private set; }", "int Id { get; }")]
    [TestCase("int Id { get; init; }", "int Id { get; init; }")]
    public async Task ExtractInterface_ExposesOnlyPublicAccessors(string member, string expected)
    {
        Write("Model.cs", $"namespace Store; public class Model {{ public {member} }}");

        await TestCli.Run(_root, ["extract-interface", "Model.cs", "IModel.cs", "--apply"], 0);

        Assert.That(Read("IModel.cs"), Does.Contain(expected));
    }

    [TestCase("Guid Id { get; set; }")]
    [TestCase("int IModel { get; set; }")]
    public async Task ExtractInterface_RejectsUnsupportedContracts(string member)
    {
        var source = $"namespace Store; public class Model {{ public {member} }}";
        Write("Model.cs", source);
        await TestCli.Run(_root, ["extract-interface", "Model.cs", "IModel.cs", "--apply"], 1);
        Assert.That(Read("Model.cs"), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_root, "IModel.cs")), Is.False);
    }

    [TestCase("Map.cs", "Missing.cs", "affected by multiple steps")]
    [TestCase("Missing.cs", "Map.cs", "Could not find")]
    public async Task Propagate_ReportsTheFirstMappingProblemWithoutWriting(
        string second,
        string third,
        string diagnostic)
    {
        var result = await TestCli.Run(_root,
            ["--summary", "propagate", "int Title", "Model.cs", "Dto.cs", "--map", "Map.cs", second, third, "--apply"], 1);

        Assert.That(result, Does.Contain(diagnostic).And.Not.Contain("Verified"));
        AssertOriginals();
    }

    [TestCase("Guid Title", "Map.cs", "Supply one primitive property")]
    [TestCase("string 1Title", "Map.cs", "Supply one primitive property")]
    [TestCase("int Title", "Map.vb", "Supply two C# classes")]
    public async Task Propagate_InvalidRequestReportsTheProblemWithoutWriting(
        string property,
        string mapping,
        string diagnostic)
    {
        var result = await TestCli.Run(_root,
            ["--summary", "propagate", property, "Model.cs", "Dto.cs", "--map", mapping, "--apply"], 1);

        Assert.That(result, Does.Contain(diagnostic).And.Not.Contain("Verified"));
        AssertOriginals();
    }

    [TestCase("Store", "Model")]
    [TestCase("Other", "Dto")]
    public async Task Propagate_IncompatibleClassesPreventAllWrites(string scope, string type)
    {
        var incompatible = $"namespace {scope}; public class {type} {{ public int Id {{ get; set; }} }}";
        Write("Dto.cs", incompatible);

        var result = await TestCli.Run(_root, ["propagate", "int Title", "Model.cs", "Dto.cs", "--map", "Map.cs", "--apply"], 1);

        Assert.That(result, Does.Contain("Choose distinct non-generic classes in the same namespace"));
        Assert.That(Read("Model.cs"), Is.EqualTo(Model));
        Assert.That(Read("Dto.cs"), Is.EqualTo(incompatible));
        Assert.That(Read("Map.cs"), Is.EqualTo(Map));
    }

    [Test]
    public async Task Propagate_ExistingPropertyBlocksEveryWrite()
    {
        var existing = Dto.Replace("int Id", "int Title");
        Write("Dto.cs", existing);
        await TestCli.Run(_root, ["propagate", "int Title", "Model.cs", "Dto.cs", "--map", "Map.cs", "--apply"], 1);
        Assert.That(Read("Dto.cs"), Is.EqualTo(existing));
        Assert.That(Read("Model.cs"), Is.EqualTo(Model));
        Assert.That(Read("Map.cs"), Is.EqualTo(Map));
    }

    [TestCase("IModel.cs")]
    [TestCase("./IModel.cs")]
    public async Task ExtractInterface_ConflictingDestinationLeavesSourceUntouched(string contract)
    {
        const string original = "// existing";
        Write("IModel.cs", original);
        await TestCli.Run(_root, ["extract-interface", "Model.cs", contract, "--apply"], 1);
        Assert.That(Read("IModel.cs"), Is.EqualTo(original));
        AssertOriginals();
    }

    [TestCase("IModel.cs")]
    [TestCase("Orders/IModel.cs")]
    [TestCase("./Orders/IModel.cs")]
    public async Task ExtractInterface_AcceptsOnlyTheSourceSibling(string contract)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Orders"));
        const string source = "Orders/Model.cs";
        const string sibling = "Orders/IModel.cs";
        Write(source, Model);

        var preview = await TestCli.Run(_root, ["extract-interface", source, contract, "--preview"], 0);
        Assert.That(preview, Does.Contain(Path.Combine("Orders", "IModel.cs")));
        Assert.That(Read(source), Is.EqualTo(Model));
        Assert.That(File.Exists(Path.Combine(_root, sibling)), Is.False);

        var result = await TestCli.Run(_root, ["extract-interface", source, contract, "--apply"], 0);
        Assert.That(result, Does.Contain("Verified 2 written files"));
        Assert.That(Read(source), Does.Contain("class Model : IModel"));
        Assert.That(Read(sibling), Does.Contain("interface IModel"));
        Assert.That(File.Exists(Path.Combine(_root, "IModel.cs")), Is.False);
    }

    [TestCase("Other/IModel.cs")]
    [TestCase("Orders/../Orders/IModel.cs")]
    [TestCase("Orders/IModel.vb")]
    public async Task ExtractInterface_RejectsInvalidDestinationsWithoutWriting(string contract)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Orders"));
        Directory.CreateDirectory(Path.Combine(_root, "Other"));
        Write("Orders/Model.cs", Model);

        await TestCli.Run(_root, ["extract-interface", "Orders/Model.cs", contract, "--apply"], 1);

        Assert.That(Read("Orders/Model.cs"), Is.EqualTo(Model));
        Assert.That(Directory.GetFiles(_root, "IModel.*", SearchOption.AllDirectories), Is.Empty);
    }

    private void AssertOriginals()
    {
        Assert.That(Read("Model.cs"), Is.EqualTo(Model));
        Assert.That(Read("Dto.cs"), Is.EqualTo(Dto));
        Assert.That(Read("Map.cs"), Is.EqualTo(Map));
    }

    private void Write(string name, string content) => File.WriteAllText(Path.Combine(_root, name), content);
    private string Read(string name) => File.ReadAllText(Path.Combine(_root, name));
}
