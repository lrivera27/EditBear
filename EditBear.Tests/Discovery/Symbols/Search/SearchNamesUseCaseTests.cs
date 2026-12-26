using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols.Search;

public class SearchNamesUseCaseTests
{
    [Test]
    public void EmptyNameListCannotProduceASuccessfulReport()
    {
        // Arrange
        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var formatter = new LookupFormatter();
        var names = new NameSearch(classifier, formatter);
        var sut = new SearchNamesUseCase(names);
        var scope = new ReadScopeResult { Request = new LookupRequest { Verb = "find" } };

        // Act
        var result = sut.Execute(scope);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Expected at least one name."));
    }
}
