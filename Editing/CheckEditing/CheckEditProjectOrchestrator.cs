namespace EditBear.Editing;

public class CheckEditProjectOrchestrator(
    ReadEditProjectUseCase readProject,
    ReadSnapshotReferencesUseCase readSnapshot,
    ReadRestoredReferencesUseCase readRestored,
    LoadEditGraphUseCase loadGraph,
    CheckEditProjectUseCase checkProject) : IOrchestrator<EditProject, Unit>
{
    public Result<Unit> Orchestrate(EditProject request)
    {
        // Load the current sources before looking for project references
        var project = readProject.Execute(request);

        if (project is not Result<ReadEditProjectResult>.Success { Value: var sources })
            return project.PropagateFailure<Unit>();

        if (sources.SnapshotProject is { } snapshotProject)
        {
            // Verify the references captured by the last successful project build
            var snapshot = readSnapshot.Execute(snapshotProject);

            // Load the graph using only the verified snapshot
            var captured = loadGraph.Execute(project, snapshot);

            // Check the proposed project against the captured compiler inputs
            return checkProject.Execute(captured);
        }

        // Resolve explicit references or the packages recorded by restore
        var restored = readRestored.Execute(request.References);

        // Load each restored dependency with its own sources and references
        var graph = loadGraph.Execute(project, restored);

        // Check the caller and its dependencies in each compilation configuration
        return checkProject.Execute(graph);
    }
}
