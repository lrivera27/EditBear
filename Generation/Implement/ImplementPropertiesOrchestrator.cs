namespace EditBear.Generation;

public class ImplementPropertiesOrchestrator(
    ParseImplementPropertiesUseCase parseArguments,
    ReadPropertyContractUseCase readContract,
    ResolvePropertyTargetsUseCase resolveTargets,
    GeneratePropertyImplementationsUseCase generateImplementations) : IOrchestrator<List<string>, GenerationPlan>
{
    public Result<GenerationPlan> Orchestrate(List<string> arguments)
    {
        // Separate the interface path, output paths and constructor option
        var parsed = parseArguments.Execute(arguments);

        if (parsed is not Result<ParseImplementPropertiesResult>.Success { Value: var request })
            return parsed.PropagateFailure<GenerationPlan>();

        // Read the ordered properties once for every requested language
        var contract = readContract.Execute(request.Contract);

        // Validate every destination and determine whether a constructor is required
        var targets = resolveTargets.Execute(contract, request);

        // Generate the requested C# and VB classes in argument order
        return generateImplementations.Execute(contract, targets);
    }
}
