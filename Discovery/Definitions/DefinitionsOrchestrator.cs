namespace EditBear.Discovery;

public class DefinitionsOrchestrator(DiscoverFilesUseCase discoverFiles, ScanDefinitionsUseCase scan)
{
    public DefinitionsResult Orchestrate(DefinitionsRequest request)
    {
        if (File.Exists(request.Path))
        {
            var file = new FileInfo(request.Path);

            // Search only the named file for declarations
            return scan.Execute([file], request);
        }

        var directory = new DirectoryInfo(request.Path);

        // Enumerate workspace files, skipping tests when requested
        var files = discoverFiles.Execute(directory, SourceScope.Workspace, request.ExcludeTests);

        // Find declarations for all requested names in one scan
        return scan.Execute(files, request);
    }
}
