namespace EditBear.Discovery.Symbols;

public class NameLookupOrchestrator(
    DiscoverLookupFilesUseCase discoverFiles,
    ScanNamesUseCase scanNames)
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        return discoverFiles.Execute(request)
            .Bind(scanNames);
    }
}
