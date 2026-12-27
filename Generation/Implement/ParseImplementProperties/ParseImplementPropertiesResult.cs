namespace EditBear.Generation;

public class ParseImplementPropertiesResult
{
    public required ReadPropertyContractRequest Contract { get; set; }
    public List<string> Outputs { get; set; } = [];
    public bool Constructor { get; set; }
}
