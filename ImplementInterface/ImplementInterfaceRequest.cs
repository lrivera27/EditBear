namespace EditBear.ImplementInterface;

internal class ImplementInterfaceRequest
{
    public string ContractPath { get; set; } = string.Empty;
    public List<string> OutputPaths { get; set; } = [];
    public bool Constructor { get; set; }
    public bool Apply { get; set; }
    public bool Preview { get; set; }
}
