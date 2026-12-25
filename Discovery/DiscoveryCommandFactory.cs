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
        var compileScope = new CompileScopeUseCase();
        var definition = new DefinitionUseCase();
        var search = new SearchUseCase();
        var symbolsOrchestrator = new SymbolsOrchestrator(discoverFiles, readScope, compileScope, definition, search);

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
            symbolsOrchestrator,
            references ?? [],
            focusOrchestrator,
            projectMapOrchestrator,
            input,
            output,
            error);
    }
}
