using EditBear.Discovery;
using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SemanticLookupOrchestratorV2Tests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-semantic-lookup-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCase("references")]
    [TestCase("callers")]
    public void QualifiedSearchDistinguishesMethodsWithTheSameName(string verb)
    {
        // Arrange
        var sut = CreateOrchestrator([]);
        var request = new LookupRequest
        {
            Verb = verb,
            Path = root.FullName,
            Selectors = ["Store.Load"],
            CountOnly = true
        };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { public void Load() { } }");
        File.WriteAllText(Path.Combine(root.FullName, "Other.cs"), """
            class Other
            {
                void Load() { }
                void Run(Store store) { Load(); store.Load(); }
            }
            """);

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Has.Property("Value").Property("Text").EqualTo("Store.Load bound references: 1" + Environment.NewLine));
    }

    [TestCase("Missing.cs", "Choose an existing directory")]
    [TestCase("Store.cs", "Cannot read --reference")]
    public void ReturnsTheFirstFailureBeforeSearching(string file, string expectedError)
    {
        // Arrange
        var missingReference = Path.Combine(root.FullName, "Missing.dll");
        var sut = CreateOrchestrator([missingReference]);
        var request = new LookupRequest
        {
            Verb = "callers",
            Path = Path.Combine(root.FullName, file),
            Selectors = ["Store.Load"]
        };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { }");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Has.Property("Error").StartsWith(expectedError));
        Assert.That(result, Has.Property("PartialOutput").Null);
    }

    private SemanticLookupOrchestratorV2 CreateOrchestrator(List<string> references)
    {
        var testFiles = new TestFileNames();
        var traversal = new FileTraversal(testFiles);
        var settings = new ProjectSettings();
        var projects = new ProjectDiscovery(settings);
        var discoverFiles = new DiscoverLookupFilesUseCase(traversal, settings, projects);
        var decoder = new SourceDecoder();
        var readScope = new ReadScopeUseCase(decoder);
        var compileScope = new CompileScopeUseCase(references);

        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var formatter = new LookupFormatter();
        var search = new SearchUseCase(binding, classifier, formatter);

        return new SemanticLookupOrchestratorV2(discoverFiles, readScope, compileScope, search);
    }
}
