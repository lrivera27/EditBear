namespace EditBear.Discovery.Symbols;

public class NameLookupOrchestratorV2(
    DiscoverLookupFilesUseCaseV2 discoverFiles,
    ReadScopeUseCaseV2 readScope,
    SearchUseCaseV2 search) : IOrchestrator<LookupRequest, LookupResult>
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        // Select the C# and VB files to search
        var files = discoverFiles.Execute(request);

        // Parse the files into syntax trees in path order
        var scope = readScope.Execute(files);

        // Find matching identifiers and format the results
        var matches = search.Execute(scope);

        return matches;
    }
}
