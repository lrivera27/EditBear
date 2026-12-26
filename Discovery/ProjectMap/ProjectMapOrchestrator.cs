namespace EditBear.Discovery;

public class ProjectMapOrchestrator(
    ParseProjectMapArgumentsUseCase parseArguments,
    DiscoverFilesUseCase discoverFiles,
    ReadProjectsUseCase readProjects) : IOrchestrator<List<string>, ProjectMapResult>
{
    public Result<ProjectMapResult> Orchestrate(List<string> arguments)
    {
        // Resolve the optional workspace directory
        var workspace = parseArguments.Execute(arguments);

        // Enumerate files under the workspace root
        var files = discoverFiles.Execute(workspace);

        // Collect workspace-relative project paths and their declared references
        return readProjects.Execute(files, workspace);
    }
}
