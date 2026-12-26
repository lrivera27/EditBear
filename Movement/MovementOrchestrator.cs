namespace EditBear.Movement;

public class MovementOrchestrator(
    MoveMethodUseCase methods,
    MoveTypeUseCase types,
    ManageFilesUseCase manage,
    CommitMovementUseCase commit)
{
    public Result<MovementPlan> Orchestrate(List<string> request, bool preview)
    {
        var planned = request[0] switch
        {
            "move-method" or "move-tests" => methods.Execute(request),
            "move-type" => types.Execute(request),
            "move-file" or "delete-files" => manage.Execute(request),
            _ => new Result<MovementPlan>.Failure("Unknown movement command.")
        };

        return planned is Result<MovementPlan>.Success { Value: var plan }
            ? commit.Execute(plan, preview)
            : planned;
    }
}
