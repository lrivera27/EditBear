using EditBear.Discovery;
using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class LookupOrchestratorTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-lookup-");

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
        var request = new LookupRequest { Verb = "find", Path = path, Selectors = ["Store"] };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("Choose an existing directory"));
    }

    [Test]
    public void ExcludingTestsKeepsBothSourceLanguagesInTheLookup()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var expected = $"Store name candidates: 2{Environment.NewLine}";
        var request = new LookupRequest
        {
            Verb = "find",
            Path = root.FullName,
            Selectors = ["Store"],
            ExcludeTests = true,
            CountOnly = true
        };
        File.WriteAllText(Path.Combine(root.FullName, "App.cs"), "class Store { }");
        File.WriteAllText(Path.Combine(root.FullName, "App.vb"), "Class Store\nEnd Class");
        File.WriteAllText(Path.Combine(root.FullName, "AppTests.cs"), "class Store { }");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Text")
            .EqualTo(expected));
    }

    [Test]
    public void UnreadableFirstSourceStopsTheWorkflow()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest { Verb = "find", Path = root.FullName, Selectors = ["Store"] };
        File.WriteAllBytes(Path.Combine(root.FullName, "A.cs"), [0x80]);
        File.WriteAllText(Path.Combine(root.FullName, "B.cs"), "class Store { }");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("Unsupported encoding"));
        Assert.That(result, Has
            .Property("Error")
            .Contains("A.cs"));
    }

    [TestCase("A.cs", "class Store { }")]
    [TestCase("A.vb", "Class Store\nEnd Class")]
    public void LaterReadFailureReportsEarlierMatchesWithoutTotals(string file, string source)
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest { Verb = "find", Path = root.FullName, Selectors = ["Store"] };
        File.WriteAllText(Path.Combine(root.FullName, file), source);
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);
        File.WriteAllText(Path.Combine(root.FullName, "C.cs"), "class Other { }");

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("B.cs"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Text")
            .Contains(file + ":1"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Text").Not.Contains("name candidates"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Text").Not.Contains("C.cs"));
    }

    [TestCase("find", "Load", "Load name candidates: 3")]
    [TestCase("references", "Load", "Load name candidates: 2")]
    [TestCase("callers", "Load", "Load name candidates: 1")]
    [TestCase("find", "load", "load name candidates: 0")]
    [TestCase("find", "Missing", "Missing name candidates: 0")]
    public void CountsOnlyTheRequestedKindsOfMatch(string verb, string selector, string expected)
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest
        {
            Verb = verb,
            Path = root.FullName,
            Selectors = [selector],
            CountOnly = true
        };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            class Store
            {
                void Load() { }
                void Run() { Load(); var name = nameof(Load); }
            }
            """);

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Text")
            .EqualTo(expected + Environment.NewLine));
    }

    [Test]
    public void RepeatedSelectorsKeepTheirOrderAndRespectEachLanguage()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest
        {
            Verb = "find",
            Path = root.FullName,
            Selectors = ["Store", "store", "@Store", "Store"],
            CountOnly = true
        };
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class @Store { }");
        File.WriteAllText(Path.Combine(root.FullName, "B.vb"), "Class STORE\nEnd Class");
        var expected = $"Store name candidates: 2{Environment.NewLine}" +
            $"store name candidates: 1{Environment.NewLine}" +
            $"@Store name candidates: 2{Environment.NewLine}" +
            $"Store name candidates: 2{Environment.NewLine}";

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Text")
            .EqualTo(expected));
    }

    [Test]
    public void CallerReportIncludesTheEnclosingMethodAndSourceLine()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest { Verb = "callers", Path = root.FullName, Selectors = ["Load"] };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            class Store
            {
                void Run()
                {
                    Load();
                }
            }
            """);

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Text")
            .Contains("Store.cs:5 in Run  Load();"));
        Assert.That(result, Has
            .Property("Value")
            .Property("Text")
            .Contains("Load name candidates: 1"));
    }

    [Test]
    public void IncompleteBatchStopsAfterTheFirstName()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest
        {
            Verb = "find",
            Path = root.FullName,
            Selectors = ["Store", "Other"]
        };
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { }\nclass Other { }");
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Text")
            .Contains("A.cs:1"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Text").Not.Contains("A.cs:2"));
    }

    [Test]
    public void EmptyNameListCannotProduceASuccessfulReport()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest { Verb = "find", Path = root.FullName };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Expected at least one name."));
    }

    [Test]
    public void CountOnlyOmitsIncompleteTotals()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var request = new LookupRequest
        {
            Verb = "find",
            Path = root.FullName,
            Selectors = ["Store", "Other"],
            CountOnly = true
        };
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { }");
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("B.cs"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Text").Empty);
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
        Assert.That(result, Has
            .Property("Value")
            .Property("Text")
            .EqualTo("Store.Load bound references: 1" + Environment.NewLine));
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
        Assert.That(result, Has
            .Property("Error")
            .StartsWith(expectedError));
        Assert.That(result, Has.Property("PartialResult").Null);
    }

    [Test]
    public void BareNamesSkipCompilationEvenWithAnUnreadableReference()
    {
        // Arrange
        var missingReference = Path.Combine(root.FullName, "Missing.dll");
        var sut = CreateOrchestrator([missingReference]);
        var request = new LookupRequest { Verb = "references", Path = root.FullName, Selectors = ["Load"] };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
    }

    private LookupOrchestrator CreateOrchestrator(List<string>? references = null)
    {
        references ??= [];
        var testFiles = new TestFileNames();
        var discoverFiles = new DiscoverFilesUseCase<LookupRequest>(testFiles);
        var settings = new ProjectSettings();
        var projects = new ProjectDiscovery(settings);
        var prepareLookup = new PrepareLookupUseCase(settings, projects);
        var decoder = new SourceDecoder();
        var readScope = new ReadScopeUseCase(decoder);
        var compileScope = new CompileScopeUseCase(references);

        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var formatter = new LookupFormatter();
        var names = new NameSearch(classifier, formatter);
        var searchNames = new SearchNamesUseCase(names);
        var searchSymbols = new SearchSymbolsUseCase(binding, classifier, formatter, names);

        return new LookupOrchestrator(
            discoverFiles,
            prepareLookup,
            readScope,
            searchNames,
            compileScope,
            searchSymbols);
    }
}
