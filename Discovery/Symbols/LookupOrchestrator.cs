namespace EditBear.Discovery.Symbols;

public class LookupOrchestrator(
    ParseLookupUseCase parseLookup,
    DiscoverFilesUseCase discoverFiles,
    PrepareLookupUseCase prepareLookup,
    ReadScopeUseCase readScope,
    SearchNamesUseCase searchNames,
    CompileScopeUseCase compileScope,
    FindSymbolTargetsUseCase findSymbolTargets,
    SearchSymbolsUseCase searchSymbols) : IOrchestrator<List<string>, LookupResult>
{
    public Result<LookupResult> Orchestrate(List<string> arguments)
    {
        // Parse the selectors, search path and options
        var parsed = parseLookup.Execute(arguments);

        if (parsed is not Result<LookupRequest>.Success { Value: var request })
            return parsed.PropagateFailure<LookupResult>();

        // Select the named file or walk the requested search root
        var files = discoverFiles.Execute(request.FileSearch);

        // Select the source files and resolve implicit imports
        var sources = prepareLookup.Execute(files, request);

        if (!request.RequiresBinding)
            // Match all bare names one file at a time
            return searchNames.Execute(sources);

        // Keep the syntax trees needed for binding
        var scope = readScope.Execute(sources);

        // Compile once for all qualified selectors in the batch
        var compiledScope = compileScope.Execute(scope);

        // Identify declarations and their related implementations in selector order
        var targets = findSymbolTargets.Execute(compiledScope);

        // Search the same compilation for references to those targets
        return searchSymbols.Execute(compiledScope, targets);
    }
}
