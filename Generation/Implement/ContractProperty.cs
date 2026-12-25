namespace EditBear.Generation;

public class ContractProperty
{
    public required string Name { get; set; }
    public required string Parameter { get; set; }
    public required string Type { get; set; }
    public bool Writable { get; set; }
}
