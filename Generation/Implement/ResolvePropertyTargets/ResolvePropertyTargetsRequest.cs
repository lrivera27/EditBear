namespace EditBear.Generation;

public class ResolvePropertyTargetsRequest :
    ICombinedRequest<ReadPropertyContractResult, ParseImplementPropertiesResult, ResolvePropertyTargetsRequest>
{
    public required string ContractName { get; set; }
    public required List<InterfaceProperty> Properties { get; set; }
    public List<string> Outputs { get; set; } = [];
    public bool Constructor { get; set; }

    public static ResolvePropertyTargetsRequest From(
        ReadPropertyContractResult contract,
        ParseImplementPropertiesResult parsed)
    {
        return new ResolvePropertyTargetsRequest
        {
            ContractName = contract.Name,
            Properties = contract.Properties,
            Outputs = parsed.Outputs,
            Constructor = parsed.Constructor
        };
    }
}
