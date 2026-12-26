using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions;

public class ParseDefinitionsArgumentsUseCaseTests
{
    [Test]
    public void ReturnsTheSelectedNameWithoutAnError()
    {
        // Arrange
        var sut = new ParseDefinitionsArgumentsUseCase();

        // Act
        var result = sut.Execute(["definitions", "Load"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsRequest>.Success>());
        Assert.That(((Result<DefinitionsRequest>.Success)result).Value.Names, Is.EqualTo(new List<string> { "Load" }));
    }

    [TestCase("Load", "--next", "after --next")]
    [TestCase("Load", "Missing.txt", "existing directory")]
    [TestCase("Store.Load", ".", "bare name")]
    public void RejectsInvalidSearchesBeforeTraversal(string name, string option, string hint)
    {
        // Arrange
        var sut = new ParseDefinitionsArgumentsUseCase();

        // Act
        var result = sut.Execute(["definitions", name, option]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsRequest>.Failure>());
        Assert.That(((Result<DefinitionsRequest>.Failure)result).Error, Does.Contain(hint));
    }
}
