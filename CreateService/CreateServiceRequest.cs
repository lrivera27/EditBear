namespace EditBear.CreateService;

internal class CreateServiceRequest
{
    public string File { get; set; } = string.Empty;
    public string Namespace { get; set; } = string.Empty;
    public string Composition { get; set; } = string.Empty;
    public string Example { get; set; } = string.Empty;
    public string? Interface { get; set; }
    public string? Consumer { get; set; }
    public List<string> Dependencies { get; set; } = [];
    public List<string> References { get; set; } = [];
}
