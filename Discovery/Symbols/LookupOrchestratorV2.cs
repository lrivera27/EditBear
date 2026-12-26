namespace EditBear.Discovery.Symbols;

public class LookupOrchestratorV2(
    DiscoverLookupFilesUseCaseV2 discoverFiles,
    ReadScopeUseCaseV2 readScope,
    SearchUseCaseV2 searchNames,
    CompileScopeUseCase compileScope,
    IUseCase<CompileScopeResult, LookupResult> searchSymbols) : IOrchestrator<LookupRequest, LookupResult>
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        // Select the C# and VB files to search
        var files = discoverFiles.Execute(request);

        // Parse the files into syntax trees in path order
        var scope = readScope.Execute(files);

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
