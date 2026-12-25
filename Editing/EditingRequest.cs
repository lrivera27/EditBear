namespace EditBear.Editing;

public class EditingRequest
{
    public string? Error { get; set; }
    public bool Apply { get; set; }
    public bool MissingMode { get; set; }
    public bool Details { get; set; }
    public bool Compact { get; set; }
    public bool Check { get; set; }
    public bool Format { get; set; }
    public bool ProjectReferences { get; set; }
    public List<EditingGroup> Groups { get; set; } = [];
    public List<string> Messages { get; set; } = [];
    public Dictionary<string, int> Counts { get; set; } = [];
    public Dictionary<string, int> Steps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CheckedPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
