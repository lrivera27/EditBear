using NUnit.Framework;

namespace EditBear.Tests.Shared;

public class OrchestratorExtensionsTests
{
    [Test]
    public void SuccessRunsTheWorkflowOnceWithTheParsedValue()
    {
        // Arrange
        var sut = new TrackingOrchestrator();
        var request = new Result<string>.Success("Load");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(sut.Calls, Is.EqualTo(1));
        Assert.That(result, Has
            .Property("Value")
            .EqualTo(4));
    }

    [Test]
    public void FailureSkipsTheWorkflowAndPropagatesOnlyTheErrorAcrossTypes()
    {
        // Arrange
        var sut = new TrackingOrchestrator();
        var request = new Result<string>.Failure("Missing name.", "Previous matches");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(sut.Calls, Is.Zero);
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Missing name."));
        Assert.That(result, Has.Property("HasPartialResult").False);
    }
}
