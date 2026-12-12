namespace EditBear.ImplementInterface;

internal class ImplementationPlan
{
    public Dictionary<string, string> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string ContractSource { get; set; } = string.Empty;
    public int PropertiesPerClass { get; set; }
    public bool HasConstructor { get; set; }
    public string Error { get; set; } = string.Empty;
}
