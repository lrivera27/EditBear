namespace EditBear.Discovery;

public class DefinitionsOrchestrator(
    PrepareDefinitionsUseCase prepareDefinitions,
    DiscoverFilesUseCase discoverFiles,
    ScanDefinitionsUseCase scan) : IOrchestrator<DefinitionsRequest, ScanDefinitionsResult>
{
    public Result<ScanDefinitionsResult> Orchestrate(DefinitionsRequest request)
    {
        // Validate the declaration names and prepare the search options
        var query = prepareDefinitions.Execute(request);

        // Select the named source file or search the workspace
        var files = discoverFiles.Execute(request.FileSearch);

        // Find declarations for all requested names in one scan
        return scan.Execute(query, files);
    }
}
