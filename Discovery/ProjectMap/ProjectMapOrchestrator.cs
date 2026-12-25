namespace EditBear.Discovery;

public class ProjectMapOrchestrator(
    DiscoverFilesUseCase discoverFiles,
    InspectProjectsUseCase inspectProjects)
{
    public ProjectMapResult Orchestrate(DirectoryInfo root)
    {
        var files = discoverFiles.Execute(root, SourceScope.Workspace);
        return inspectProjects.Execute(root, files);
    }
}
