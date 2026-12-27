using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions.Prepare;

public class PrepareDefinitionsUseCaseTests
{
    [Test]
    public void KeepsTheRequestedSpellingsAndCountOption()
    {
        // Arrange
        var sut = new PrepareDefinitionsUseCase();
        var request = new DefinitionsRequest { Names = ["Load", "load", "Load"], CountOnly = true };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Names")
            .EqualTo(new List<string> { "Load", "load", "Load" }));
        Assert.That(result, Has
            .Property("Value")
            .Property("CountOnly").True);
    }
}
