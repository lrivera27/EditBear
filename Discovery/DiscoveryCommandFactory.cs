using EditBear.Discovery.Inspect;
using EditBear.Discovery.Symbols;

namespace EditBear.Discovery;

public class DiscoveryCommandFactory
{
    public DiscoveryCommand Create(TextReader? input, TextWriter output, TextWriter error, List<string>? references = null)
    {
        var testFileNames = new TestFileNames();
        var discoverFiles = new DiscoverFilesUseCase<LookupRequest>(testFileNames);
        var parseFocusQuery = new ParseFocusQueryUseCase();
        var decoder = new SourceDecoder();

        references ??= [];
        var settings = new ProjectSettings();
        var projects = new ProjectDiscovery(settings);
        var prepareLookup = new PrepareLookupUseCase(settings, projects);
        var readScope = new ReadScopeUseCase(decoder);
        var compileScope = new CompileScopeUseCase(references);

        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var formatter = new LookupFormatter();
        var names = new NameSearch(classifier, formatter);
        var searchNames = new SearchNamesUseCase(names);
        var searchSymbols = new SearchSymbolsUseCase(binding, classifier, formatter, names);
        var parseLookup = new ParseLookupUseCase(references);
        var lookupOrchestrator = new LookupOrchestrator(
            discoverFiles,
            prepareLookup,
            readScope,
            searchNames,
            compileScope,
            searchSymbols);

        var parseDefinition = new ParseDefinitionUseCase(references);
        var definition = new DefinitionUseCase(binding);
        var definitionOrchestrator = new DefinitionOrchestrator(
            discoverFiles,
            prepareLookup,
            readScope,
            compileScope,
            definition);

        var focusSource = new FocusSource(testFileNames);
        var focus = new FocusUseCase(decoder, focusSource);
        var focusFiles = new DiscoverFilesUseCase<ParseFocusQueryResult>(testFileNames);
        var focusOrchestrator = new FocusOrchestrator(parseFocusQuery, focusFiles, focus);

        var inspectProjects = new InspectProjectsUseCase();
        var workspaceFiles = new DiscoverFilesUseCase<DiscoverFilesRequest>(testFileNames);
        var projectMapOrchestrator = new ProjectMapOrchestrator(workspaceFiles, inspectProjects);

        var parseDefinitionsArguments = new ParseDefinitionsArgumentsUseCase();
        var prepareDefinitions = new PrepareDefinitionsUseCase();
        var locations = new DefinitionLocationFormatter();
        var scanDefinitions = new ScanDefinitionsUseCase(decoder, locations);
        var definitionFiles = new DiscoverFilesUseCase<PrepareDefinitionsResult>(testFileNames);
        var definitionsOrchestrator = new DefinitionsOrchestrator(prepareDefinitions, definitionFiles, scanDefinitions);
        var reportDefinitions = new ReportDefinitionsUseCase(output, locations);

        var parseInspection = new ParseInspectionUseCase();
        var inspectSources = new InspectSourcesUseCase();

        return new DiscoveryCommand(
            parseInspection,
            inspectSources,
            parseDefinitionsArguments,
            definitionsOrchestrator,
            reportDefinitions,
            parseLookup,
            lookupOrchestrator,
            parseDefinition,
            definitionOrchestrator,
            focusOrchestrator,
            projectMapOrchestrator,
            input,
            output,
            error);
    }
}
