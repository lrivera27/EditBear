namespace EditBear.Discovery;

public class ProjectMapOrchestrator(
    DiscoverFilesUseCase<DiscoverFilesRequest> discoverFiles,
    InspectProjectsUseCase inspectProjects) : IOrchestrator<DiscoverFilesRequest, ProjectMapResult>
{
    public Result<ProjectMapResult> Orchestrate(DiscoverFilesRequest request)
    {
        // Enumerate files under the workspace root
        var files = discoverFiles.Execute(request);

        // List each C# and VB project with its declared project and package references
        return inspectProjects.Execute(files);
    }
}
