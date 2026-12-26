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
    public void FailedBatchPreservesStructuredMatchesForEverySelector()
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

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<DefinitionsResult>.Failure>());
        var partial = GetPartialResult(result);
        Assert.That(partial.Query, Is.SameAs(query));
        Assert.That(partial.Matches["Store"].Locations[0].Path, Is.EqualTo(relative));
        Assert.That(partial.Matches["Load"].Locations[0].Line, Is.EqualTo(1));
        Assert.That(partial.Matches["Load"].Count, Is.EqualTo(1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FailedFirstReadPreservesTheQueryAndReportsNoMatches(bool countOnly)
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
        var partial = GetPartialResult(result);
        Assert.That(partial.Query, Is.SameAs(query));
        Assert.That(partial.Matches["Store"].Locations, Is.Empty);
        Assert.That(result, Has
            .Property("Error")
            .Contains("Missing.cs"));
    }

    private ScanDefinitionsUseCase CreateUseCase()
    {
        var decoder = new SourceDecoder();

        return new ScanDefinitionsUseCase(decoder);
    }

    private DefinitionsResult GetPartialResult(Result<DefinitionsResult> result)
    {
        if (result is Result<DefinitionsResult>.Failure { PartialResult: { } partial })
        {
            return partial;
        }

        throw new AssertionException("Expected an incomplete definition scan.");
    }
}
