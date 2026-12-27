using EditBear.Discovery.Inspect;
using EditBear.Discovery.Symbols;

namespace EditBear.Discovery;

public class DiscoveryCommandFactory
{
    public DiscoveryCommand Create(TextReader? input, TextWriter output, TextWriter error, List<string>? references = null)
    {
        var testFileNames = new TestFileNames();
        var discoverFiles = new DiscoverFilesUseCase(testFileNames);
        var decoder = new SourceDecoder();

        references ??= [];
        var prepareLookup = new PrepareLookupUseCase();
        var sourceFiles = new LookupSourceFiles(decoder);
        var readScope = new ReadScopeUseCase(sourceFiles);
        var compileScope = new CompileScopeUseCase(references);

        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var searchNames = new SearchNamesUseCase(sourceFiles, classifier);
        var findSymbolTargets = new FindSymbolTargetsUseCase(binding);
        var searchSymbols = new SearchSymbolsUseCase(binding, classifier);
        var parseLookup = new ParseLookupUseCase(references);
        var lookupOrchestrator = new LookupOrchestrator(
            parseLookup,
            discoverFiles,
            prepareLookup,
            readScope,
            searchNames,
            compileScope,
            findSymbolTargets,
            searchSymbols);

        var parseDefinition = new ParseDefinitionUseCase(references);
        var projectFiles = new LocalProjectFiles();
        var settings = new ProjectSettings();
        var resolveCaller = new ResolveCallerUseCase(projectFiles, settings);
        var resolveLibrary = new ResolveLibraryUseCase(projectFiles, settings);
        var definitionSourcesOrchestrator = new DefinitionSourcesOrchestrator(
            parseDefinition,
            resolveCaller,
            resolveLibrary,
            discoverFiles,
            prepareLookup);
        var definition = new DefinitionUseCase(binding);
        var definitionOrchestrator = new DefinitionOrchestrator(readScope, compileScope, definition);

        var parseFocusArguments = new ParseFocusArgumentsUseCase(input);
        var parseFocusQuery = new ParseFocusQueryUseCase();
        var prepareFocusFiles = new PrepareFocusFilesUseCase(testFileNames);
        var findFocusCandidates = new FindFocusCandidatesUseCase(decoder);
        var selectFocusExcerpts = new SelectFocusExcerptsUseCase();
        var focusOrchestrator = new FocusOrchestrator(
            parseFocusArguments,
            parseFocusQuery,
            discoverFiles,
            prepareFocusFiles,
            findFocusCandidates,
            selectFocusExcerpts);

        var parseProjectMapArguments = new ParseProjectMapArgumentsUseCase();
        var readProjects = new ReadProjectsUseCase();
        var projectMapOrchestrator = new ProjectMapOrchestrator(parseProjectMapArguments, discoverFiles, readProjects);

        var parseDefinitionsArguments = new ParseDefinitionsArgumentsUseCase();
        var prepareDefinitions = new PrepareDefinitionsUseCase();
        var scanDefinitions = new ScanDefinitionsUseCase(decoder);
        var definitionsOrchestrator = new DefinitionsOrchestrator(prepareDefinitions, discoverFiles, scanDefinitions);
        var sourceMatches = new SourceMatchFormatter();

        var parseInspection = new ParseInspectionUseCase();
        var readInspectionSource = new ReadInspectionSourceUseCase();
        var indexInspectionSource = new IndexInspectionSourceUseCase();
        var inspectionMatcher = new InspectionMemberMatcher();
        var readInspectionExcerpt = new ReadInspectionExcerptUseCase(inspectionMatcher);
        var readInspectionSections = new ReadInspectionSectionsUseCase(inspectionMatcher);
        var inspectOrchestrator = new InspectOrchestrator(
            readInspectionSource,
            indexInspectionSource,
            readInspectionExcerpt,
            readInspectionSections);

        return new DiscoveryCommand(
            parseInspection,
            inspectOrchestrator,
            parseDefinitionsArguments,
            definitionsOrchestrator,
            sourceMatches,
            lookupOrchestrator,
            definitionSourcesOrchestrator,
            definitionOrchestrator,
            focusOrchestrator,
            projectMapOrchestrator,
            output,
            error);
    }
}
