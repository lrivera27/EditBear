namespace EditBear.Editing;

public class ParseEditingRequest
{
    public List<string> Arguments { get; set; } = [];
    public List<string> PlannedPaths { get; set; } = [];
    public string? Root { get; set; }
}
