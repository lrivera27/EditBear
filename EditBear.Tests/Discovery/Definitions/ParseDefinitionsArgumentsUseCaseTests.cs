using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions;

public class ParseDefinitionsArgumentsUseCaseTests
{
    [Test]
    public void PreservesRepeatedNamesAndOptionsWithoutOpeningThePath()
    {
        // Arrange
        var sut = new ParseDefinitionsArgumentsUseCase();

        // Act
        var result = sut.Execute(["definitions", "Load", "Missing.cs", "--next", "Load", "--count", "--exclude-tests"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsRequest>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Names")
            .EqualTo(new List<string> { "Load", "Load" }));
        Assert.That(result, Has
            .Property("Value")
            .Property("Path")
            .EqualTo("Missing.cs"));
        Assert.That(result, Has
            .Property("Value")
            .Property("CountOnly").True);
        Assert.That(result, Has
            .Property("Value")
            .Property("ExcludeTests").True);
    }

    [TestCase("Load", "--next", "after --next")]
    [TestCase("--next", "Load", "Usage: definitions")]
    public void RejectsMalformedArguments(string name, string option, string hint)
    {
        // Arrange
        var sut = new ParseDefinitionsArgumentsUseCase();

        // Act
        var result = sut.Execute(["definitions", name, option]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsRequest>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains(hint));
    }
}
