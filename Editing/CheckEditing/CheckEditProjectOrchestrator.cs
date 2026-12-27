namespace EditBear.Editing;

public class CheckEditProjectOrchestrator(
    ReadEditProjectUseCase readProject,
    ReadSnapshotReferencesUseCase readSnapshot,
    ReadRestoredReferencesUseCase readRestored,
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

            // Check the project using only the verified snapshot
            return checkProject.Execute(project, snapshot);
        }

        // Resolve explicit references or the packages recorded by restore
        var restored = readRestored.Execute(request.References);

        // Check the complete project against its resolved references
        return checkProject.Execute(project, restored);
    }
}
