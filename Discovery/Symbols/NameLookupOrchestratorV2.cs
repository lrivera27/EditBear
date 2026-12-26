namespace EditBear.Discovery.Symbols;

public class NameLookupOrchestratorV2(
    DiscoverLookupFilesUseCaseV2 discoverFiles,
    ReadScopeUseCaseV2 readScope,
    SearchUseCaseV2 search)
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        return discoverFiles.Execute(request)
            .Bind(readScope)
            .Bind(search);
    }
}
