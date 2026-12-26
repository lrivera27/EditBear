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
        var settings = new ProjectSettings();
        var projects = new ProjectDiscovery(settings);
        var prepareLookup = new PrepareLookupUseCase(settings, projects);
        var sourceFiles = new LookupSourceFiles(decoder);
        var readScope = new ReadScopeUseCase(sourceFiles);
        var compileScope = new CompileScopeUseCase(references);

        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var formatter = new LookupFormatter();
        var searchNames = new SearchNamesUseCase(sourceFiles, classifier, formatter);
        var searchSymbols = new SearchSymbolsUseCase(binding, classifier, formatter);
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
        var definition = new DefinitionUseCase(binding);
        var definitionOrchestrator = new DefinitionOrchestrator(
            parseDefinition,
            discoverFiles,
            prepareLookup,
            readScope,
            compileScope,
            definition);

        var parseFocusArguments = new ParseFocusArgumentsUseCase(input);
        var parseFocusQuery = new ParseFocusQueryUseCase();
        var focusSource = new FocusSource(testFileNames);
        var focus = new FocusUseCase(decoder, focusSource);
        var focusOrchestrator = new FocusOrchestrator(parseFocusArguments, parseFocusQuery, discoverFiles, focus);

        var parseProjectMapArguments = new ParseProjectMapArgumentsUseCase();
        var readProjects = new ReadProjectsUseCase();
        var projectMapOrchestrator = new ProjectMapOrchestrator(parseProjectMapArguments, discoverFiles, readProjects);

        var parseDefinitionsArguments = new ParseDefinitionsArgumentsUseCase();
        var prepareDefinitions = new PrepareDefinitionsUseCase();
        var scanDefinitions = new ScanDefinitionsUseCase(decoder);
        var definitionsOrchestrator = new DefinitionsOrchestrator(prepareDefinitions, discoverFiles, scanDefinitions);
        var definitionLocations = new DefinitionLocationFormatter();

        var parseInspection = new ParseInspectionUseCase();
        var inspectSources = new InspectSourcesUseCase();
        var inspectOrchestrator = new InspectOrchestrator(parseInspection, inspectSources);

        return new DiscoveryCommand(
            inspectOrchestrator,
            parseDefinitionsArguments,
            definitionsOrchestrator,
            definitionLocations,
            lookupOrchestrator,
            definitionOrchestrator,
            focusOrchestrator,
            projectMapOrchestrator,
            output,
            error);
    }
}
