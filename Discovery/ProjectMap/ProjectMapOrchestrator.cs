namespace EditBear.Discovery;

public class ProjectMapOrchestrator(
    DiscoverFilesUseCase discoverFiles,
    InspectProjectsUseCase inspectProjects)
{
    public ProjectMapResult Orchestrate(DirectoryInfo root)
    {
        // Enumerate files under the workspace root
        var files = discoverFiles.Execute(root, SourceScope.Workspace);

        // List each C# and VB project with its declared project and package references
        return inspectProjects.Execute(root, files);
    }
}
