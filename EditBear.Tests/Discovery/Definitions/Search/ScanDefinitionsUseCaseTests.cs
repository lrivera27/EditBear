using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions.Search;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ScanDefinitionsUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-scan-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void FailedBatchPreservesOnlyTheFirstSelectorsLocations()
    {
        // Arrange
        var sut = CreateUseCase();
        var source = new FileInfo(Path.Combine(root.FullName, "A.cs"));
        File.WriteAllText(source.FullName, "class Store { void Load() {} }");
        var missing = new FileInfo(Path.Combine(root.FullName, "Missing.cs"));
        var query = new DefinitionsRequest { Names = ["Store", "Load"] };
        var input = new DiscoverFilesResult<PrepareDefinitionsResult>
        {
            Request = new PrepareDefinitionsResult { Request = query, DistinctNames = ["Store", "Load"] },
            Files = [source, missing]
        };
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, source.FullName);
        var expected = $"Definition {relative}:1{Environment.NewLine}";

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsResult>.Failure>());
        Assert.That(result, Has
            .Property("PartialOutput")
            .EqualTo(expected));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FailureBeforeAnyMatchDoesNotProduceOutput(bool countOnly)
    {
        // Arrange
        var sut = CreateUseCase();
        var missing = new FileInfo(Path.Combine(root.FullName, "Missing.cs"));
        var query = new DefinitionsRequest { Names = ["Store"], CountOnly = countOnly };
        var input = new DiscoverFilesResult<PrepareDefinitionsResult>
        {
            Request = new PrepareDefinitionsResult { Request = query, DistinctNames = ["Store"] },
            Files = [missing]
        };

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsResult>.Failure>());
        Assert.That(result, Has.Property("PartialOutput").Null);
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Search incomplete."));
    }

    private ScanDefinitionsUseCase CreateUseCase()
    {
        var decoder = new SourceDecoder();
        var formatter = new DefinitionLocationFormatter();

        return new ScanDefinitionsUseCase(decoder, formatter);
    }
}
