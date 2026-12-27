namespace EditBear.Movement;

public class MoveFileOrchestrator(ParseFileMoveUseCase parse, PlanFileMoveUseCase plan)
    : IOrchestrator<List<string>, MovementPlan>
{
    public Result<MovementPlan> Orchestrate(List<string> arguments)
    {
        // Match a single source to a single destination
        var request = parse.Execute(arguments);

        // Capture the original bytes and validate the destination
        return plan.Execute(request);
    }
}
