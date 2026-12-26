namespace EditBear.Discovery;

public class SourceMatch
{
    public required string Kind { get; set; }
    public string Path { get; set; } = string.Empty;
    public int Line { get; set; }
    public string? Snippet { get; set; }
    public string? Method { get; set; }
}
