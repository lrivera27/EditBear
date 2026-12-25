namespace EditBear.Discovery.Symbols;

public class NameHit
{
    public string Kind { get; set; } = string.Empty;
    public string File { get; set; } = string.Empty;
    public int Line { get; set; }
    public string? Caller { get; set; }
    public string? Snippet { get; set; }
}
