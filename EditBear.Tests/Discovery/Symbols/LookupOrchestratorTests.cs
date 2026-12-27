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
        var arguments = new List<string> { "find", "Store", path };

        // Act
        var result = sut.Orchestrate(arguments);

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
        var arguments = new List<string> { "find", "Store", root.FullName, "--exclude-tests", "--count" };
        File.WriteAllText(Path.Combine(root.FullName, "App.cs"), "class Store { }");
        File.WriteAllText(Path.Combine(root.FullName, "App.vb"), "Class Store\nEnd Class");
        File.WriteAllText(Path.Combine(root.FullName, "AppTests.cs"), "class Store { }");

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .Exactly(1)
            .Property("Count")
            .EqualTo(2));
    }

    [Test]
    public void UnreadableFirstSourceStopsTheWorkflow()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "find", "Store", root.FullName };
        File.WriteAllBytes(Path.Combine(root.FullName, "A.cs"), [0x80]);
        File.WriteAllText(Path.Combine(root.FullName, "B.cs"), "class Store { }");

        // Act
        var result = sut.Orchestrate(arguments);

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
        var arguments = new List<string> { "find", "Store", root.FullName };
        File.WriteAllText(Path.Combine(root.FullName, file), source);
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);
        File.WriteAllText(Path.Combine(root.FullName, "C.cs"), "class Other { }");

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("B.cs"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches")
            .Exactly(1)
            .Property("IsPartial").True);
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches")
            .Exactly(1)
            .Property("Hits")
            .Exactly(1)
            .Property("Path")
            .EndsWith(file));
    }

    [TestCase("find", "Load", 3)]
    [TestCase("references", "Load", 2)]
    [TestCase("callers", "Load", 1)]
    [TestCase("find", "load", 0)]
    [TestCase("find", "Missing", 0)]
    public void CountsOnlyTheRequestedKindsOfMatch(string verb, string selector, int expected)
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { verb, selector, root.FullName, "--count" };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            class Store
            {
                void Load() { }
                void Run() { Load(); var name = nameof(Load); }
            }
            """);

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .Exactly(1)
            .Property("Count")
            .EqualTo(expected));
    }

    [Test]
    public void RepeatedSelectorsKeepTheirOrderAndRespectEachLanguage()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "find", "Store", root.FullName, "--next", "store", "--next", "@Store", "--next", "Store", "--count" };
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class @Store { }");
        File.WriteAllText(Path.Combine(root.FullName, "B.vb"), "Class STORE\nEnd Class");
        var expected = new List<SelectorMatches>
        {
            new() { Selector = "Store", Count = 2 },
            new() { Selector = "store", Count = 1 },
            new() { Selector = "@Store", Count = 2 },
            new() { Selector = "Store", Count = 2 }
        };

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .EqualTo(expected)
            .UsingPropertiesComparer());
    }

    [Test]
    public void QualifiedWildcardFollowsOverridesAndImplementationsWithoutInflatingTheMemberCount()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "callers", "IStore.L*", root.FullName, "--count" };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            interface IStore { void Load(); }
            class Store : IStore { public virtual void Load() { } }
            class Cache : Store { public override void Load() { } }
            class Reader
            {
                void Run(IStore contract, Store store, Cache cache)
                {
                    contract.Load();
                    store.Load();
                    cache.Load();
                }
            }
            """);
        var expected = new List<SelectorMatches>
        {
            new() { Selector = "IStore.L*", MemberCount = 1, Count = 3 }
        };

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .EqualTo(expected)
            .UsingPropertiesComparer());
    }

    [Test]
    public void RepeatedSelectorsKeepTheirPlacesBeforeTheFirstMissingDeclaration()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string>
        {
            "callers", "Store.Load", root.FullName, "--next", "Load", "--next", "Store.Load",
            "--next", "Store.Missing", "--next", "Load", "--count"
        };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { void Load() { } void Run() => Load(); }");
        var expected = new List<SelectorMatches>
        {
            new() { Selector = "Store.Load", MemberCount = 1, Count = 1 },
            new() { Selector = "Load", Count = 1 },
            new() { Selector = "Store.Load", MemberCount = 1, Count = 1 },
            new() { Selector = "Store.Missing", MemberCount = 0 }
        };

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("No matching declaration for Store.Missing."));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches")
            .EqualTo(expected)
            .UsingPropertiesComparer());
    }

    [Test]
    public void IncompleteFirstSearchTakesPrecedenceOverLaterAmbiguity()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "callers", "Store.Run", root.FullName, "--next", "Store.Load", "--count" };
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), """
            class Store
            {
                void Run() { }
                void Load() => Run();
                void Load(int number) { }
            }
            """);
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);
        var expected = new List<SelectorMatches>
        {
            new() { Selector = "Store.Run", MemberCount = 1, Count = 1, IsPartial = true }
        };

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Search incomplete. Unsupported encoding"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches")
            .EqualTo(expected)
            .UsingPropertiesComparer());
    }

    [Test]
    public void CallerReportIncludesTheEnclosingMethodAndSourceLine()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "callers", "Load", root.FullName };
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
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .Exactly(1)
            .Property("Hits")
            .Exactly(1)
            .Property("Method")
            .EqualTo("Run"));
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .Exactly(1)
            .Property("Hits")
            .Exactly(1)
            .Property("Snippet")
            .EqualTo("Load();"));
    }

    [Test]
    public void IncompleteBatchStopsAfterTheFirstName()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "find", "Store", root.FullName, "--next", "Other" };
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { }\nclass Other { }");
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches").Count.EqualTo(1));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches")
            .Exactly(1)
            .Property("Selector")
            .EqualTo("Store"));
    }

    [Test]
    public void MissingSelectorStopsAtArgumentParsing()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "find" };

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Usage: find"));
    }

    [Test]
    public void CountOnlyOmitsIncompleteTotals()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = new List<string> { "find", "Store", root.FullName, "--next", "Other", "--count" };
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { }");
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("B.cs"));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches")
            .Exactly(1)
            .Property("Hits").Empty);
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Matches")
            .Exactly(1)
            .Property("IsPartial").True);
    }

    [TestCase("references")]
    [TestCase("callers")]
    public void QualifiedSearchDistinguishesMethodsWithTheSameName(string verb)
    {
        // Arrange
        var sut = CreateOrchestrator([]);
        var arguments = new List<string> { verb, "Store.Load", root.FullName, "--count" };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { public void Load() { } }");
        File.WriteAllText(Path.Combine(root.FullName, "Other.cs"), """
            class Other
            {
                void Load() { }
                void Run(Store store) { Load(); store.Load(); }
            }
            """);

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .Exactly(1)
            .Property("Count")
            .EqualTo(1));
    }

    [TestCase("Missing.cs", "Choose an existing directory")]
    [TestCase("Store.cs", "Cannot read --reference")]
    public void ReturnsTheFirstFailureBeforeSearching(string file, string expectedError)
    {
        // Arrange
        var missingReference = Path.Combine(root.FullName, "Missing.dll");
        var sut = CreateOrchestrator([missingReference]);
        var path = Path.Combine(root.FullName, file);
        var arguments = new List<string> { "callers", "Store.Load", path };
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { }");

        // Act
        var result = sut.Orchestrate(arguments);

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
        var arguments = new List<string> { "references", "Load", root.FullName };

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupResult>.Success>());
    }

    private LookupOrchestrator CreateOrchestrator(List<string>? compilerReferences = null)
    {
        compilerReferences ??= [];
        var parseLookup = new ParseLookupUseCase([]);
        var testFiles = new TestFileNames();
        var discoverFiles = new DiscoverFilesUseCase(testFiles);
        var prepareLookup = new PrepareLookupUseCase();
        var decoder = new SourceDecoder();
        var sourceFiles = new LookupSourceFiles(decoder);
        var readScope = new ReadScopeUseCase(sourceFiles);
        var compileScope = new CompileScopeUseCase(compilerReferences);

        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var searchNames = new SearchNamesUseCase(sourceFiles, classifier);
        var findSymbolTargets = new FindSymbolTargetsUseCase(binding);
        var searchSymbols = new SearchSymbolsUseCase(binding, classifier);

        return new LookupOrchestrator(
            parseLookup,
            discoverFiles,
            prepareLookup,
            readScope,
            searchNames,
            compileScope,
            findSymbolTargets,
            searchSymbols);
    }
}
