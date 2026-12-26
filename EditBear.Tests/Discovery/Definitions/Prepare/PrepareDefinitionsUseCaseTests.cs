using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions.Prepare;

public class PrepareDefinitionsUseCaseTests
{
    [Test]
    public void SelectsDistinctSpellingsWithoutChangingReportOrder()
    {
        // Arrange
        var sut = new PrepareDefinitionsUseCase();
        var request = new DefinitionsRequest { Names = ["Load", "load", "Load"] };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("DistinctNames")
            .EqualTo(new List<string> { "Load", "load" }));
        Assert.That(result, Has
            .Property("Value")
            .Property("Request")
            .SameAs(request));
        Assert.That(request.Names, Is.EqualTo(new List<string> { "Load", "load", "Load" }));
    }
}
