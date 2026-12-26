using EditBear.Discovery;
using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class NameLookupOrchestratorV2Tests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-name-lookup-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void MissingRootPreservesTheDiscoveryError()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var path = Path.Combine(root.FullName, "Missing");
        var request = new LookupRequest { Path = path, Selectors = ["Store"] };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ReadScopeResult>.Failure>());
        Assert.That(result, Has.Property("Error").Contains("Choose an existing directory"));
    }

    [Test]
    public void UnreadableFirstSourceStopsTheWorkflow()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest { Path = root.FullName, Selectors = ["Store"] };
        File.WriteAllBytes(Path.Combine(root.FullName, "A.cs"), [0x80]);
        File.WriteAllText(Path.Combine(root.FullName, "B.cs"), "class Store { }");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ReadScopeResult>.Failure>());
        Assert.That(result, Has.Property("Error").Contains("Unsupported encoding"));
        Assert.That(result, Has.Property("Error").Contains("A.cs"));
    }

    [TestCase("A.cs", "class Store { }")]
    [TestCase("A.vb", "Class Store\nEnd Class")]
    public void LaterReadFailurePreservesEarlierSourcesForSearch(string file, string source)
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest { Path = root.FullName, Selectors = ["Store"] };
        File.WriteAllText(Path.Combine(root.FullName, file), source);
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);
        File.WriteAllText(Path.Combine(root.FullName, "C.cs"), "class Other { }");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ReadScopeResult>.Success>());
        Assert.That(result, Has.Property("Value").Property("ReadFailure").Contains("B.cs"));
        Assert.That(result, Has.Property("Value").Property("Sources").Count.EqualTo(1));
    }

    private NameLookupOrchestratorV2 CreateOrchestrator()
    {
        var testFiles = new TestFileNames();
        var traversal = new FileTraversal(testFiles);
        var discoverFiles = new DiscoverLookupFilesUseCaseV2(traversal);
        var decoder = new SourceDecoder();
        var readScope = new ReadScopeUseCaseV2(decoder);

        return new NameLookupOrchestratorV2(discoverFiles, readScope);
    }
}
