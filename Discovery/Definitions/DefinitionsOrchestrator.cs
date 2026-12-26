namespace EditBear.Discovery;

public class DefinitionsOrchestrator(
    DiscoverFilesUseCase<DefinitionsRequest> discoverFiles,
    ScanDefinitionsUseCase scan) : IOrchestrator<DefinitionsRequest, DefinitionsResult>
{
    public Result<DefinitionsResult> Orchestrate(DefinitionsRequest request)
    {
        // Select the named source file or search the workspace
        var files = discoverFiles.Execute(request);

        // Find declarations for all requested names in one scan
        return scan.Execute(files);
    }
}
