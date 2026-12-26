using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Focus.ParseFocusQuery;

public class ParseFocusQueryUseCaseTests
{
    [Test]
    public void KeepsTheFirstSpellingOfEachLiteral()
    {
        // Arrange
        var sut = new ParseFocusQueryUseCase();
        var request = new FocusRequest
        {
            Directory = new DirectoryInfo("."),
            Terms = ["Store", "READ", "store", "Read"]
        };

        // Act
        var query = sut.Execute(request);

        // Assert
        Assert.That(query, Has
            .Property("Value")
            .Property("Terms")
            .Property("Names")
            .EqualTo(new List<string> { "Store", "READ" }));
        Assert.That(query, Has
            .Property("Value")
            .Property("Terms")
            .Property("FromDescription").False);
    }

    [TestCase("Support OrderStore.SaveOrder for pending records.", "SaveOrder")]
    [TestCase("Handle missing prices", "price")]
    [TestCase("Reject the value -42", "-42")]
    public void ExtractsTermsFromDescriptions(string description, string expected)
    {
        // Arrange
        var sut = new ParseFocusQueryUseCase();
        var request = new FocusRequest { Directory = new DirectoryInfo("."), Description = description };

        // Act
        var query = sut.Execute(request);

        // Assert
        Assert.That(query, Has
            .Property("Value")
            .Property("Terms")
            .Property("Names")
            .Contains(expected));
        Assert.That(query, Has
            .Property("Value")
            .Property("Terms")
            .Property("FromDescription").True);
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
        var request = new FocusRequest
        {
            Directory = new DirectoryInfo("."),
            Description = description,
            Terms = terms.ToList()
        };

        // Act
        var query = sut.Execute(request);

        // Assert
        Assert.That(query, Is.TypeOf<Result<ParseFocusQueryResult>.Failure>());
    }
}
