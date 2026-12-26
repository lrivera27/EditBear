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
        var parseLookup = new ParseLookupUseCase();
        var readScope = new ReadScopeUseCase(decoder);
        references ??= [];
        var compileScope = new CompileScopeUseCase(references);
        var definition = new DefinitionUseCase();
        var search = new SearchUseCase();
        var traversal = new FileTraversal(testFileNames);
        var lookupFiles = new DiscoverLookupFilesUseCase(traversal);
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
            references,
            focusOrchestrator,
            projectMapOrchestrator,
            input,
            output,
            error);
    }
}
