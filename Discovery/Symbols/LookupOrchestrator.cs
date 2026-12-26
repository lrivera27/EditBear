namespace EditBear.Discovery.Symbols;

public class LookupOrchestrator(
    ParseLookupUseCase parseLookup,
    DiscoverFilesUseCase discoverFiles,
    PrepareLookupUseCase prepareLookup,
    ReadScopeUseCase readScope,
    SearchNamesUseCase searchNames,
    CompileScopeUseCase compileScope,
    SearchSymbolsUseCase searchSymbols) : IOrchestrator<List<string>, LookupResult>
{
    public Result<LookupResult> Orchestrate(List<string> arguments)
    {
        // Parse the selectors, search path and options
        var parsed = parseLookup.Execute(arguments);

        if (parsed is not Result<LookupRequest>.Success { Value: var request })
        {
            return parsed.PropagateFailure<LookupResult>();
        }

        // Select the named file or walk the requested search root
        var files = discoverFiles.Execute(request.FileSearch);

        // Select the source files and resolve implicit imports
        var sources = prepareLookup.Execute(files, request);

        // Parse the files into syntax trees in path order
        var scope = readScope.Execute(sources);

        if (!request.RequiresBinding)
        {
            // Match bare names directly in the syntax trees
            return searchNames.Execute(scope);
        }

        // Compile once for all qualified selectors in the batch
        var compiledScope = compileScope.Execute(scope);

        // Resolve the requested symbols and report matches in request order
        var matches = searchSymbols.Execute(compiledScope);

        return matches;
    }
}
