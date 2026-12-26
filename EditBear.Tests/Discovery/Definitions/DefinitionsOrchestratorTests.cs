using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions;

public class DefinitionsOrchestratorTests
{
    [TestCase("at least one declaration name")]
    [TestCase("bare name", "Store", "Store.Load")]
    [TestCase("existing directory", "Load")]
    public void ValidatesNamesBeforeCheckingTheSearchPath(string expected, params string[] names)
    {
        // Arrange
        var prepare = new PrepareDefinitionsUseCase();
        var testFiles = new TestFileNames();
        var discover = new DiscoverFilesUseCase<PrepareDefinitionsResult>(testFiles);
        var decoder = new SourceDecoder();
        var formatter = new DefinitionLocationFormatter();
        var scan = new ScanDefinitionsUseCase(decoder, formatter);
        var sut = new DefinitionsOrchestrator(prepare, discover, scan);
        var request = new DefinitionsRequest { Names = names.ToList(), Path = string.Empty };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains(expected));
    }
}
