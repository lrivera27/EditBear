namespace EditBear.Generation;

public class ImplementMethodOrchestrator(
    ParseImplementMethodUseCase parse,
    ResolveImplementationMethodUseCase resolve,
    PlanMethodImplementationUseCase planMethod,
    CheckGenerationPlanUseCase checkPlan) : IOrchestrator<List<string>, GenerationPlan>
{
    public Result<GenerationPlan> Orchestrate(List<string> arguments)
    {
        // Read the selector and validate the requested body before loading the project
        var parsed = parse.Execute(arguments);

        if (parsed is not Result<ParseImplementMethodResult>.Success { Value: var request })
            return parsed.PropagateFailure<GenerationPlan>();

        // Bind the target class and identify the missing interface method
        var method = resolve.Execute(request.Selection);

        // Insert the requested body using the resolved signature
        var plan = planMethod.Execute(method, request);

        // Check the replacement against the original project
        return checkPlan.Execute(method, plan);
    }
}
