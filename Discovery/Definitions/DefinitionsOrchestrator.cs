namespace EditBear.Discovery;

public class DefinitionsOrchestrator(
    PrepareDefinitionsUseCase prepareDefinitions,
    DiscoverFilesUseCase<PrepareDefinitionsResult> discoverFiles,
    ScanDefinitionsUseCase scan) : IOrchestrator<DefinitionsRequest, DefinitionsResult>
{
    public Result<DefinitionsResult> Orchestrate(DefinitionsRequest request)
    {
        // Validate the declaration names and select distinct spellings
        var query = prepareDefinitions.Execute(request);

        // Select the named source file or search the workspace
        var files = discoverFiles.Execute(query);

        // Find declarations for all requested names in one scan
        return scan.Execute(files);
    }
}
