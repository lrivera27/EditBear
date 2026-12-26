namespace EditBear.Generation;

public class PlanPropertyImplementationsRequest :
    ICombinedRequest<ReadPropertyContractResult, ParseImplementPropertiesResult, PlanPropertyImplementationsRequest>
{
    public required ReadPropertyContractResult Contract { get; set; }
    public required string ContractPath { get; set; }
    public List<string> Outputs { get; set; } = [];
    public bool Constructor { get; set; }

    public static PlanPropertyImplementationsRequest From(
        ReadPropertyContractResult contract,
        ParseImplementPropertiesResult parsed)
    {
        return new PlanPropertyImplementationsRequest
        {
            Contract = contract,
            ContractPath = parsed.Contract.Path,
            Outputs = parsed.Outputs,
            Constructor = parsed.Constructor
        };
    }
}
