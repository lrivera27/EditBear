namespace EditBear.Discovery;

public class DefinitionsOrchestrator(DiscoverFilesUseCase discoverFiles, ScanDefinitionsUseCase scan)
{
    public DefinitionsResult Orchestrate(DefinitionsRequest request)
    {
        if (File.Exists(request.Path))
        {
            var file = new FileInfo(request.Path);
            return scan.Execute([file], request);
        }

        var directory = new DirectoryInfo(request.Path);
        var files = discoverFiles.Execute(directory, SourceScope.Workspace, request.ExcludeTests);
        return scan.Execute(files, request);
    }
}
