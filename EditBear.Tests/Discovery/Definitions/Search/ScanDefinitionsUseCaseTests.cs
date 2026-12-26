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
    public void DirectScanCountsEachSpellingOnceWithoutChangingTheInput()
    {
        // Arrange
        var sut = CreateUseCase();
        var file = new FileInfo(Path.Combine(root.FullName, "Store.cs"));
        File.WriteAllText(file.FullName, "class Store { void Load() {} }");
        var request = new ScanDefinitionsRequest { Files = [file], Names = ["Load", "load", "Load"] };

        // Act
        var result = sut.Execute(request);

        // Assert
        var scan = GetCompletedScan(result);
        Assert.That(scan.Matches["Load"].Count, Is.EqualTo(1));
        Assert.That(scan.Matches["load"].Count, Is.Zero);
        Assert.That(request.Names, Is.EqualTo(new List<string> { "Load", "load", "Load" }));
    }

    [Test]
    public void FailedBatchPreservesStructuredMatchesForEverySelector()
    {
        // Arrange
        var sut = CreateUseCase();
        var source = new FileInfo(Path.Combine(root.FullName, "A.cs"));
        File.WriteAllText(source.FullName, "class Store { void Load() {} }");
        var missing = new FileInfo(Path.Combine(root.FullName, "Missing.cs"));
        var input = new ScanDefinitionsRequest
        {
            Names = ["Store", "Load"],
            Files = [source, missing]
        };
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, source.FullName);

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ScanDefinitionsResult>.Failure>());
        var partial = GetPartialResult(result);
        Assert.That(partial.Matches["Store"].Locations[0].Path, Is.EqualTo(relative));
        Assert.That(partial.Matches["Load"].Locations[0].Line, Is.EqualTo(1));
        Assert.That(partial.Matches["Load"].Count, Is.EqualTo(1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FailedFirstReadReportsNoMatches(bool countOnly)
    {
        // Arrange
        var sut = CreateUseCase();
        var missing = new FileInfo(Path.Combine(root.FullName, "Missing.cs"));
        var input = new ScanDefinitionsRequest
        {
            Names = ["Store"],
            CountOnly = countOnly,
            Files = [missing]
        };

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ScanDefinitionsResult>.Failure>());
        var partial = GetPartialResult(result);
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

    private ScanDefinitionsResult GetCompletedScan(Result<ScanDefinitionsResult> result)
    {
        if (result is Result<ScanDefinitionsResult>.Success success)
        {
            return success.Value;
        }

        throw new AssertionException("Expected a completed definition scan.");
    }

    private ScanDefinitionsResult GetPartialResult(Result<ScanDefinitionsResult> result)
    {
        if (result is Result<ScanDefinitionsResult>.Failure { PartialResult: { } partial })
        {
            return partial;
        }

        throw new AssertionException("Expected an incomplete definition scan.");
    }
}
