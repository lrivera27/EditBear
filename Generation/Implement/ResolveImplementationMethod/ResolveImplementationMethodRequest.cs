namespace EditBear.Generation;

public class ResolveImplementationMethodRequest
{
    public required string ContractPath { get; set; }
    public required string TargetPath { get; set; }
    public required string Selector { get; set; }
}
