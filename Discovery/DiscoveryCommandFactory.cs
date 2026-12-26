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
        var searchSymbols = new SearchSymbolsUseCase(binding, classifier);
        var parseLookup = new ParseLookupUseCase(references);
        var lookupOrchestrator = new LookupOrchestrator(
            parseLookup,
            discoverFiles,
            prepareLookup,
            readScope,
            searchNames,
            compileScope,
            searchSymbols);

        var parseDefinition = new ParseDefinitionUseCase(references);
        var resolveProject = new ResolveProjectUseCase();
        var definitionSourcesOrchestrator = new DefinitionSourcesOrchestrator(
            parseDefinition,
            resolveProject,
            discoverFiles,
            prepareLookup);
        var definition = new DefinitionUseCase(binding);
        var definitionOrchestrator = new DefinitionOrchestrator(readScope, compileScope, definition);

        var parseFocusArguments = new ParseFocusArgumentsUseCase(input);
        var parseFocusQuery = new ParseFocusQueryUseCase();
        var findFocusCandidates = new FindFocusCandidatesUseCase(decoder, testFileNames);
        var selectFocusExcerpts = new SelectFocusExcerptsUseCase();
        var focusOrchestrator = new FocusOrchestrator(
            parseFocusArguments,
            parseFocusQuery,
            discoverFiles,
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
        var readInspectionSections = new ReadInspectionSectionsUseCase();
        var inspectOrchestrator = new InspectOrchestrator(readInspectionSource, readInspectionSections);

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
