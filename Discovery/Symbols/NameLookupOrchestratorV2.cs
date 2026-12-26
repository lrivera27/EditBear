namespace EditBear.Discovery.Symbols;

public class NameLookupOrchestratorV2(
    DiscoverLookupFilesUseCaseV2 discoverFiles,
    ReadScopeUseCaseV2 readScope,
    SearchUseCaseV2 search) : IOrchestrator<LookupRequest, LookupResult>
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        var files = discoverFiles.Execute(request);
        var scope = readScope.Execute(files);
        var matches = search.Execute(scope);

        return matches;
    }
}
