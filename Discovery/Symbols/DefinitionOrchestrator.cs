namespace EditBear.Discovery.Symbols;

public class DefinitionOrchestrator(
    DiscoverLookupFilesUseCase discoverFiles,
    ReadScopeUseCase readScope,
    CompileScopeUseCase compileScope,
    DefinitionUseCase definition)
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        return discoverFiles.Execute(request)
            .Bind(readScope)
            .Bind(compileScope)
            .Bind(definition);
    }
}
