using EditBear.Generation;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Generation.CheckGeneration;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CheckGenerationTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-check-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void MatchingOutputCannotVerifyAnObsoleteContract()
    {
        // Arrange
        var contract = Path.Combine(root.FullName, "IService.cs");
        var output = Path.Combine(root.FullName, "Service.cs");
        File.WriteAllText(contract, "public interface IService { int Version { get; } }");
        File.WriteAllText(output, "public class Service : IService { }");
        var plan = new GenerationPlan
        {
            Changes = [new SourceChange { Path = output, Text = "public class Service : IService { }" }],
            ContractPath = contract,
            OriginalContract = "public interface IService { }"
        };
        var input = new CheckGenerationRequest { Plan = plan, Mode = GenerationMode.Verify };
        var validate = new ValidateGenerationUseCase(new SourceWriter(), new GenerationRules());
        var verify = new VerifyGenerationUseCase();
        var sut = new CheckGenerationOrchestrator(validate, verify);

        // Act
        var checkedPlan = sut.Orchestrate(input);

        // Assert
        Assert.That(checkedPlan, Has
            .Property("Error")
            .EqualTo("Interface changed during planning."));
        Assert.That(File.ReadAllText(output), Is.EqualTo("public class Service : IService { }"));
    }
}
