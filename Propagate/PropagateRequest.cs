namespace EditBear.Propagate;

internal class PropagateRequest
{
    public List<string> Properties { get; set; } = [];
    public Dictionary<string, string> Transforms { get; set; } = new(StringComparer.Ordinal);
    public List<string> References { get; set; } = [];
    public bool CheckProject { get; set; }
    public string? MappingRoot { get; set; }
    public string Model { get; set; } = string.Empty;
    public string Dto { get; set; } = string.Empty;
    public List<string> Mappings { get; set; } = [];
    public bool Preview { get; set; }
}
