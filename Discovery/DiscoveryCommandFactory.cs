using EditBear.Discovery.Inspect;
using EditBear.Discovery.Symbols;

namespace EditBear.Discovery;

public class DiscoveryCommandFactory
{
    public DiscoveryCommand Create(TextReader? input, TextWriter output, TextWriter error, List<string>? references = null)
    {
        var testFileNames = new TestFileNames();
        var discoverFiles = new DiscoverFilesUseCase(testFileNames);
        var parseFocusQuery = new ParseFocusQueryUseCase();
        var decoder = new SourceDecoder();

        references ??= [];
        var traversal = new FileTraversal(testFileNames);
        var settings = new ProjectSettings();
        var projects = new ProjectDiscovery(settings);
        var lookupFiles = new DiscoverLookupFilesUseCase(traversal, settings, projects);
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
            lookupFiles,
            readScope,
            searchNames,
            compileScope,
            searchSymbols);

        var parseDefinition = new ParseDefinitionUseCase(references);
        var definition = new DefinitionUseCase(binding);
        var definitionOrchestrator = new DefinitionOrchestrator(lookupFiles, readScope, compileScope, definition);

        var focusSource = new FocusSource(testFileNames);
        var focus = new FocusUseCase(decoder, focusSource);
        var focusOrchestrator = new FocusOrchestrator(parseFocusQuery, discoverFiles, focus);

        var inspectProjects = new InspectProjectsUseCase();
        var projectMapOrchestrator = new ProjectMapOrchestrator(discoverFiles, inspectProjects);

        var parseDefinitionsArguments = new ParseDefinitionsArgumentsUseCase();
        var scanDefinitions = new ScanDefinitionsUseCase(decoder);
        var definitionsOrchestrator = new DefinitionsOrchestrator(discoverFiles, scanDefinitions);
        var reportDefinitions = new ReportDefinitionsUseCase(output);

        var parseInspection = new ParseInspectionUseCase();
        var inspectSources = new InspectSourcesUseCase();
        var inspectOrchestrator = new InspectOrchestrator(parseInspection, inspectSources);

        return new DiscoveryCommand(
            inspectOrchestrator,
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
