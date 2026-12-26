namespace EditBear.Discovery.Symbols;

public class NameLookupOrchestrator(
    DiscoverLookupFilesUseCase discoverFiles,
    ReadScopeUseCase readScope,
    SearchUseCase search)
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        return discoverFiles.Execute(request)
            .Bind(readScope)
            .Bind(search);
    }
}
