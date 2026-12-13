namespace EditBear.Propagate;

internal class PropagateRequest
{
    public string Property { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string Dto { get; set; } = string.Empty;
    public List<string> Mappings { get; set; } = [];
    public bool Preview { get; set; }
}
