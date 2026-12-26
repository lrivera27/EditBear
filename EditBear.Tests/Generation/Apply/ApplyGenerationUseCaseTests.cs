using EditBear.Generation;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Generation.Apply;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ApplyGenerationUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-apply-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ChangedReusedDestinationPreservesTheSourceAfterPlanning()
    {
        // Arrange
        var source = Path.Combine(root.FullName, "A.cs");
        var reused = Path.Combine(root.FullName, "B.cs");
        File.WriteAllText(source, "namespace App;\nclass A {}\nclass B {}\n");
        File.WriteAllText(reused, "namespace App;\nclass B {}\n");
        var writer = new SourceWriter();
        var plan = PlanExtraction(writer, source);
        File.WriteAllText(reused, "namespace App;\nclass Changed {}\n");
        var sut = new ApplyGenerationUseCase(writer);

        // Act
        var written = sut.Execute(plan);

        // Assert
        Assert.That(written, Is.TypeOf<Result<List<WriteOutcome>>.Failure>());
        Assert.That(written, Has.Property("HasPartialResult").False);
        Assert.That(File.ReadAllText(source), Is.EqualTo("namespace App;\nclass A {}\nclass B {}\n"));
        Assert.That(File.ReadAllText(reused), Is.EqualTo("namespace App;\nclass Changed {}\n"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void MissingReusedDestinationPreservesTheSourceAfterPlanning()
    {
        // Arrange
        var source = Path.Combine(root.FullName, "A.cs");
        var reused = Path.Combine(root.FullName, "B.cs");
        File.WriteAllText(source, "namespace App;\nclass A {}\nclass B {}\n");
        File.WriteAllText(reused, "namespace App;\nclass B {}\n");
        var writer = new SourceWriter();
        var plan = PlanExtraction(writer, source);
        File.Delete(reused);
        var sut = new ApplyGenerationUseCase(writer);

        // Act
        var written = sut.Execute(plan);

        // Assert
        Assert.That(written, Is.TypeOf<Result<List<WriteOutcome>>.Failure>());
        Assert.That(written, Has.Property("HasPartialResult").False);
        Assert.That(File.ReadAllText(source), Is.EqualTo("namespace App;\nclass A {}\nclass B {}\n"));
        Assert.That(File.Exists(reused), Is.False);
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    [Test]
    public void ReportsVerifiedWritesIfTheContractChangesAfterValidation()
    {
        // Arrange
        var destination = Path.Combine(root.FullName, "Service.cs");
        var contract = Path.Combine(root.FullName, "IService.cs");
        File.WriteAllText(contract, "public interface IService { int Version { get; } }");
        var plan = new GenerationPlan
        {
            Changes = [new SourceChange { Path = destination, Text = "public class Service : IService { }" }],
            ContractPath = contract,
            OriginalContract = "public interface IService { }"
        };
        var sut = new ApplyGenerationUseCase(new SourceWriter());

        // Act
        var written = sut.Execute(plan);

        // Assert
        Assert.That(written, Is.TypeOf<Result<List<WriteOutcome>>.Failure>());
        Assert.That(written, Has
            .Property("Error")
            .EqualTo("Interface changed while writing."));
        Assert.That(written, Has
            .Property("PartialResult")
            .Matches<List<WriteOutcome>>(items => items is [{ Replaced: true, Error: null }] && items[0].Path == destination));
        Assert.That(File.ReadAllText(destination), Is.EqualTo("public class Service : IService { }"));
    }

    private GenerationPlan PlanExtraction(SourceWriter writer, string source)
    {
        var rules = new GenerationRules();
        var parse = new ParseExtractTypesArgumentsUseCase();
        var resolve = new ResolveExtractionSourcesUseCase(writer, rules);
        var plan = new PlanExtractionUseCase(rules);
        var extractTypesOrchestrator = new ExtractTypesOrchestrator(parse, resolve, plan);
        var arguments = new ExtractTypesArguments { Arguments = [source, "B"] };
        var result = extractTypesOrchestrator.Orchestrate(arguments);

        if (result is Result<GenerationPlan>.Success success)
            return success.Value;

        throw new AssertionException("Expected the existing destination to match before the edit.");
    }
}
