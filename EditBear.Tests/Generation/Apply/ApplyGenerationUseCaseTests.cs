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
        var plan = PlanExtraction(writer, [source, "B"]);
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
        var plan = PlanExtraction(writer, [source, "B"]);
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
    [Platform("Win")]
    public void ExtractionVerifiesEachDestinationBeforeRemovingItsDeclarationWhenALockArrivesLate()
    {
        // Arrange
        var first = Path.Combine(root.FullName, "First.cs");
        var second = Path.Combine(root.FullName, "Second.cs");
        File.WriteAllText(first, "namespace Demo;\nclass First { }\nclass Apple { }\n");
        File.WriteAllText(second, "namespace Demo;\nclass Second { }\nclass Pear { }\n");
        var writer = new SourceWriter();
        var plan = PlanExtraction(writer, [first, "Apple", second, "Pear"]);
        var rules = new GenerationRules();
        var validate = new ValidateGenerationUseCase(writer, rules);
        var request = new CheckGenerationRequest { Plan = plan, Mode = GenerationMode.Apply };
        var validated = validate.Execute(request);
        Assert.That(validated, Is.TypeOf<Result<GenerationPlan>.Success>());
        using var handle = File.Open(second, FileMode.Open, FileAccess.Read, FileShare.Read);
        var sut = new ApplyGenerationUseCase(writer);

        // Act
        var result = sut.Execute(plan);

        // Assert
        Assert.That(result, Is.TypeOf<Result<List<WriteOutcome>>.Failure>());
        Assert.That(result, Has
            .Property("PartialResult")
            .Matches<List<WriteOutcome>>(ReportsVerifiedDestinations));
        Assert.That(File.ReadAllText(first), Does.Not.Contain("class Apple"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "Apple.cs")), Does.Contain("class Apple"));
        Assert.That(File.ReadAllText(second), Does.Contain("class Pear"));
        Assert.That(File.ReadAllText(Path.Combine(root.FullName, "Pear.cs")), Does.Contain("class Pear"));
        Assert.That(root.GetFiles("*.tmp"), Is.Empty);
    }

    private bool ReportsVerifiedDestinations(List<WriteOutcome> writes)
    {
        var report = new ChangeReport();
        var lines = report.WriteDetails(root.FullName, writes);

        return lines.SequenceEqual(["Verified Apple.cs", "Verified First.cs", "Verified Pear.cs", "Write failed Second.cs"]);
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

    private GenerationPlan PlanExtraction(SourceWriter writer, List<string> names)
    {
        var rules = new GenerationRules();
        var parse = new ParseExtractTypesArgumentsUseCase();
        var resolve = new ResolveExtractionSourcesUseCase(writer, rules);
        var plan = new PlanExtractionUseCase();
        var extractTypesOrchestrator = new ExtractTypesOrchestrator(parse, resolve, plan);
        var arguments = new ExtractTypesArguments { Arguments = names };
        var result = extractTypesOrchestrator.Orchestrate(arguments);

        if (result is Result<GenerationPlan>.Success success)
            return success.Value;

        throw new AssertionException("Expected a valid extraction plan.");
    }
}
