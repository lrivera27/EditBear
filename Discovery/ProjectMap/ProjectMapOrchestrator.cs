namespace EditBear.Discovery;

public class ProjectMapOrchestrator(
    ParseProjectMapUseCase parseProjectMap,
    DiscoverFilesUseCase discoverFiles,
    InspectProjectsUseCase inspectProjects) : IOrchestrator<List<string>, ProjectMapResult>
{
    public Result<ProjectMapResult> Orchestrate(List<string> arguments)
    {
        // Resolve the optional workspace directory
        var request = parseProjectMap.Execute(arguments);

        // Enumerate files under the workspace root
        var files = discoverFiles.Execute(request);

        // List each C# and VB project with its declared project and package references
        return inspectProjects.Execute(files, request);
    }
}
