namespace EditBear.Discovery.Symbols;

public class SemanticLookupOrchestratorV2(
    DiscoverLookupFilesUseCase discoverFiles,
    ReadScopeUseCase readScope,
    CompileScopeUseCase compileScope,
    SearchUseCase search) : IOrchestrator<LookupRequest, LookupResult>
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        // Collect the source files and project settings for the lookup
        var files = discoverFiles.Execute(request);

        // Parse the source files into syntax trees
        var scope = readScope.Execute(files);

        // Compile the C# sources so each reference can be resolved
        var compiledScope = compileScope.Execute(scope);

        // Find references to the requested symbols and format the matches
        var matches = search.Execute(compiledScope);

        return matches;
    }
}
