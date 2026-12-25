using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Focus;

public class ParseFocusQueryUseCaseTests
{
    [Test]
    public void KeepsTheFirstSpellingOfEachLiteral()
    {
        // Arrange
        var sut = new ParseFocusQueryUseCase();
        var terms = new List<string> { "Store", "READ", "store", "Read" };

        // Act
        var query = sut.Execute(terms, description: null);

        // Assert
        Assert.That(query?.Names, Is.EqualTo(new List<string> { "Store", "READ" }));
        Assert.That(query?.FromDescription, Is.False);
    }

    [TestCase("Support OrderStore.SaveOrder for pending records.", "SaveOrder")]
    [TestCase("Handle missing prices", "price")]
    [TestCase("Reject the value -42", "-42")]
    public void ExtractsTermsFromDescriptions(string description, string expected)
    {
        // Arrange
        var sut = new ParseFocusQueryUseCase();
        var terms = new List<string>();

        // Act
        var query = sut.Execute(terms, description);

        // Assert
        Assert.That(query?.Names, Does.Contain(expected));
        Assert.That(query?.FromDescription, Is.True);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(null, " ")]
    [TestCase(null, "--other")]
    [TestCase("Search Store", "Read")]
    [TestCase(null, "a", "b", "c", "d", "e", "f", "g", "h", "i")]
    public void RejectsInvalidQueryInputs(string? description, params string[] terms)
    {
        // Arrange
        var sut = new ParseFocusQueryUseCase();
        var literals = terms.ToList();

        // Act
        var query = sut.Execute(literals, description);

        // Assert
        Assert.That(query, Is.Null);
    }
}
