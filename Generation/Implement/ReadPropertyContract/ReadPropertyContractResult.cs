namespace EditBear.Generation;

public class ReadPropertyContractResult
{
    public required string Path { get; set; }
    public required string Source { get; set; }
    public required string Namespace { get; set; }
    public required string Name { get; set; }
    public List<InterfaceProperty> Properties { get; set; } = [];
}
