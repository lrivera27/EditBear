using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.Propagate;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class PropagateCommandTests
{
    private const string Model = "class Model { public int Id { get; set; } }";
    private const string View = "class View\n{\n    public int Id { get; set; }\n}\n";
    private const string Mapper = "class Mapper { View ToView(Model m) => new() { Id = m.Id }; }";
    private const string Mapped = "class Mapper\n{\n    View Show(Model m) => new() { Id = m.Id, Price = m.Price * 100m, Size = m.Size };\n"
        + "    Model Save(View v) { return new Model\n    {\n        Id = v.Id,\n"
        + "        Price = v.Price / 100m,\n        Size = v.Size,\n    }; }\n}";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Path.Combine(folder.FullName, "Model.cs"), Model);
        File.WriteAllText(Path.Combine(folder.FullName, "View.cs"), View);
        File.WriteAllText(Path.Combine(folder.FullName, "Mapper.cs"), Mapper);
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void PreviewReportsModelsInArgumentOrderBeforeMappersWithoutWriting()
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["propagate", "string Title", "View.cs", "Model.cs", "--map", "Mapper.cs",
            "--root", folder.FullName, "--preview"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        var listing = output
            .ToString()
            .ReplaceLineEndings("\n");
        Assert.That(listing, Is.EqualTo("Would change View.cs\nWould change Model.cs\nWould change Mapper.cs\n"));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Model.cs")), Is.EqualTo(Model));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "View.cs")), Is.EqualTo(View));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Mapper.cs")), Is.EqualTo(Mapper));
    }

    [Test]
    public void DiscoveryAppliesDirectionalOverridesAndCountsEachMappingFileOnce()
    {
        // Arrange
        var sut = CreateCommand();
        var mapper = Path.Combine(folder.FullName, "Mapper.cs");
        File.WriteAllText(mapper, "class Mapper\n{\n    View Show(Model m) => new() { Id = m.Id };\n"
            + "    Model Save(View v) { return new Model\n    {\n        Id = v.Id,\n    }; }\n}");
        List<string> arguments = ["propagate", "Model", "View", "--properties", "decimal Price", "int Size = 3",
            "--map-all", "--set", "View.Price", "value * 100m", "--set", "Model.Price", "value / 100m",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("propagated 2 properties through the model, DTO and 1 mapping file. Verified 3 files"));
        Assert.That(File.ReadAllText(mapper), Is.EqualTo(Mapped));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "View.cs")), Is.EqualTo(
            "class View\n{\n    public decimal Price { get; set; }\n    public int Size { get; set; } = 3;\n    public int Id { get; set; }\n}\n"));
    }

    [Test]
    public void ExtendsMultilineInitializerWithoutATrailingComma()
    {
        // Arrange
        var sut = CreateCommand();
        var mapper = Path.Combine(folder.FullName, "Mapper.cs");
        File.WriteAllText(mapper, "class Mapper { View Show(Model m) => new()\r\n    {\r\n        Id = m.Id\r\n    }; }");

        // Act
        var exit = sut.Run(["propagate", "int Price", "Model.cs", "View.cs", "--map", "Mapper.cs",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(mapper), Is.EqualTo(
            "class Mapper { View Show(Model m) => new()\r\n    {\r\n        Id = m.Id,\r\n        Price = m.Price\r\n    }; }"));
    }

    [TestCase("Id = m.Id", "Id = m.Id,\n        Price = m.Price };")]
    [TestCase("Id = m.Id,", "Id = m.Id,\n        Price = m.Price, };")]
    public void AppendsAssignmentsBeforeASameLineClosingBrace(string previous, string expected)
    {
        // Arrange
        var sut = CreateCommand();
        var mapper = Path.Combine(folder.FullName, "Mapper.cs");
        File.WriteAllText(mapper, $"class Mapper {{ View Show(Model m) => new() {{\n        {previous} }}; }}");

        // Act
        var exit = sut.Run(["propagate", "int Price", "Model.cs", "View.cs", "--map", "Mapper.cs",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(mapper), Does.Contain(expected));
    }

    [Test]
    public void SecondStepExtendsTheFirstStepsTransformedProjection()
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["refactor", "propagate", "Model", "View", "--properties", "int Price",
            "--map-all", "--set", "View.Price", "value * 2",
            "--then", "propagate", "Model", "View", "--properties", "int Stock", "--map-all",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Mapper.cs")), Is.EqualTo(
            "class Mapper { View ToView(Model m) => new() { Id = m.Id, Price = m.Price * 2, Stock = m.Stock }; }"));
        Assert.That(output.ToString(), Does.Contain(", then propagated Stock through the model, DTO and 1 mapping file. Verified 3 files"));
    }

    [Test]
    public void MapperInsideAModelAddsNoExtraMappingFile()
    {
        // Arrange
        var sut = CreateCommand();
        var model = Path.Combine(folder.FullName, "Model.cs");
        File.WriteAllText(model, "class Model { public int Id { get; set; } View Show(Model m) => new() { Id = m.Id }; }");
        List<string> arguments = ["propagate", "int Size", "Model.cs", "View.cs", "--map", "Model.cs",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(model), Does.Contain("Id = m.Id, Size = m.Size"));
        Assert.That(output.ToString(), Does.Contain("propagated Size through the model, DTO and 0 mapping files. Verified 2 files"));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Mapper.cs")), Is.EqualTo(Mapper));
    }

    [TestCase("View Bad(Model m) => null;", "Unsupported projection")]
    [TestCase("View Bad(Model m, int id) => new() { };", "Choose one input")]
    [TestCase("View Bad(Model m) => new() { Id = m.Id + 1 };", "Expected direct projection")]
    [TestCase("View Bad(Model m) => new() { Id = m.Id, Id = m.Id };", "Unsupported or duplicate assignments")]
    [TestCase("int Ignore(Model m) => 0;", "No direct mapping")]
    public void InvalidSecondMapperLeavesFirstMapperAndBothClassesUntouched(string method, string failure)
    {
        // Arrange
        var sut = CreateCommand();
        File.WriteAllText(Path.Combine(folder.FullName, "Other.cs"), $"class Other {{ {method} }}");
        List<string> arguments = ["propagate", "int Size", "Model.cs", "View.cs", "--map", "Mapper.cs", "Other.cs",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(failure));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Model.cs")), Is.EqualTo(Model));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "View.cs")), Is.EqualTo(View));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Mapper.cs")), Is.EqualTo(Mapper));
    }

    [TestCase("View.Size", "++value", "Unsupported transformation for View.Size.")]
    [TestCase("View.Size", "value + other", "Unsupported transformation for View.Size.")]
    [TestCase("View.Size", "value /* ignored */", "Unsupported transformation for View.Size.")]
    [TestCase("Model.Size", "value", "Missing mapping or unused --set.")]
    public void RejectsUnsupportedOrUnusedOverrides(string key, string transform, string failure)
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["propagate", "Model", "View", "--properties", "int Size", "--map-all",
            "--set", key, transform, "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(failure));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Mapper.cs")), Is.EqualTo(Mapper));
    }

    [TestCase("Missing.cs", "Model Size", "Expected one C# class Missing.cs.")]
    [TestCase("Model.cs", "Model Size", "Supply one primitive property.")]
    [TestCase("Model.cs", "int Size", "Could not find Unknown.cs.")]
    public void ValidatesClassesThenPropertiesThenFilesBeforeOverrides(string model, string property, string failure)
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["propagate", property, model, "View.cs", "--map", "Unknown.cs", "--set",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(failure));
        Assert.That(output.ToString(), Is.Empty);
    }

    private RefactoringCommand CreateCommand()
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], true, writer);
    }
}
