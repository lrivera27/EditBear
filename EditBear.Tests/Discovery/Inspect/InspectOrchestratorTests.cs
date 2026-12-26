using EditBear.Discovery.Inspect;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Inspect;

public class InspectOrchestratorTests
{
    [TestCase]
    [TestCase("inspect")]
    [TestCase("find", "Store.cs")]
    [TestCase("inspect", "Missing.cs", "--next")]
    public void RejectsMalformedArgumentsBeforeReadingAnyFile(params string[] arguments)
    {
        // Arrange
        var parser = new ParseInspectionUseCase();
        var inspection = new InspectSourcesUseCase();
        var sut = new InspectOrchestrator(parser, inspection);
        var input = arguments.ToList();

        // Act
        var result = sut.Orchestrate(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<InspectionResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("inspect File [Method]"));
        Assert.That(result, Has.Property("PartialResult").Null);
    }
}
