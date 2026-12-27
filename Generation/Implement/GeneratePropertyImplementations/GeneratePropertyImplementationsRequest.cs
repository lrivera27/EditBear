namespace EditBear.Generation;

public class GeneratePropertyImplementationsRequest :
    ICombinedRequest<ReadPropertyContractResult, ResolvePropertyTargetsResult, GeneratePropertyImplementationsRequest>
{
    public required ReadPropertyContractResult Contract { get; set; }
    public bool IncludeConstructor { get; set; }
    public List<PropertyImplementationTarget> Targets { get; set; } = [];

    public static GeneratePropertyImplementationsRequest From(
        ReadPropertyContractResult contract,
        ResolvePropertyTargetsResult targets)
    {
        return new GeneratePropertyImplementationsRequest
        {
            Contract = contract,
            IncludeConstructor = targets.IncludeConstructor,
            Targets = targets.Targets
        };
    }
}
