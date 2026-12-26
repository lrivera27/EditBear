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
        var parseLookup = new ParseLookupUseCase(references);
        var readScope = new ReadScopeUseCase(decoder);
        var compileScope = new CompileScopeUseCase(references);
        var binding = new SymbolBinding();
        var definition = new DefinitionUseCase(binding);
        var formatter = new LookupFormatter();
        var classifier = new NameClassifier(binding);
        var search = new SearchUseCase(binding, classifier, formatter);
        var traversal = new FileTraversal(testFileNames);
        var settings = new ProjectSettings();
        var projects = new ProjectDiscovery(settings);
        var lookupFiles = new DiscoverLookupFilesUseCase(traversal, settings, projects);
        var nameLookupOrchestrator = new NameLookupOrchestrator(lookupFiles, readScope, search);
        var semanticLookupOrchestrator = new SemanticLookupOrchestrator(lookupFiles, readScope, compileScope, search);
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
            nameLookupOrchestrator,
            semanticLookupOrchestrator,
            definitionOrchestrator,
            focusOrchestrator,
            projectMapOrchestrator,
            input,
            output,
            error);
    }

    public DiscoveryCommandV2 CreateV2(TextWriter output, TextWriter error, List<string>? references = null)
    {
        references ??= [];
        var testFileNames = new TestFileNames();
        var traversal = new FileTraversal(testFileNames);
        var settings = new ProjectSettings();
        var discoverFiles = new DiscoverLookupFilesUseCaseV2(traversal, settings);

        var decoder = new SourceDecoder();
        var readScope = new ReadScopeUseCaseV2(decoder);
        var compileScope = new CompileScopeUseCase(references);

        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var formatter = new LookupFormatter();
        var searchNames = new SearchUseCaseV2(classifier, formatter);
        var searchSymbols = new SearchUseCase(binding, classifier, formatter);

        var parseLookup = new ParseLookupUseCaseV2(references);
        var lookupOrchestratorV2 = new LookupOrchestratorV2(
            discoverFiles,
            readScope,
            searchNames,
            compileScope,
            searchSymbols);

        return new DiscoveryCommandV2(parseLookup, lookupOrchestratorV2, output, error);
    }
}
