namespace EditBear.Discovery.Symbols;

public class SemanticLookupOrchestrator(
    DiscoverLookupFilesUseCase discoverFiles,
    ReadScopeUseCase readScope,
    CompileScopeUseCase compileScope,
    SearchUseCase search)
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        return discoverFiles.Execute(request)
            .Bind(readScope)
            .Bind(compileScope)
            .Bind(search);
    }
}
