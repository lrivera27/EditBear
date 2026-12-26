using EditBear.Discovery;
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
        var decoder = new SourceDecoder();
        var sourceFiles = new LookupSourceFiles(decoder);
        var sut = new SearchNamesUseCase(sourceFiles, classifier, formatter);
        var files = new PrepareLookupResult { Request = new LookupRequest { Verb = "find" } };

        // Act
        var result = sut.Execute(files);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Expected at least one name."));
    }
}
