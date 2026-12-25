using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions;

public class ParseDefinitionsArgumentsUseCaseTests
{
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
        Assert.That(result.Request, Is.Null);
        Assert.That(result.Error, Does.Contain(hint));
    }
}
