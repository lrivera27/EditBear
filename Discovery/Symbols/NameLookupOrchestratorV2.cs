namespace EditBear.Discovery.Symbols;

public class NameLookupOrchestratorV2(
    DiscoverLookupFilesUseCaseV2 discoverFiles,
    ReadScopeUseCaseV2 readScope)
{
    public Result<ReadScopeResult> Orchestrate(LookupRequest request)
    {
        return discoverFiles.Execute(request)
            .Bind(readScope);
    }
}
