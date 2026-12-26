namespace EditBear.Generation;

public class ImplementPropertiesOrchestrator(
    ParseImplementPropertiesUseCase parse,
    ReadPropertyContractUseCase read,
    PlanPropertyImplementationsUseCase plan) : IOrchestrator<List<string>, GenerationPlan>
{
    public Result<GenerationPlan> Orchestrate(List<string> arguments)
    {
        // Separate the interface path, output paths and constructor option
        var parsed = parse.Execute(arguments);

        if (parsed is not Result<ParseImplementPropertiesResult>.Success { Value: var request })
            return parsed.PropagateFailure<GenerationPlan>();

        // Read the ordered properties once for every requested language
        var contract = read.Execute(request.Contract);

        // Plan all destinations against the same contract
        return plan.Execute(contract, request);
    }
}
