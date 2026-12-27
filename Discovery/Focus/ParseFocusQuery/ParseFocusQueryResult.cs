namespace EditBear.Discovery;

public class ParseFocusQueryResult
{
    public IReadOnlyList<string> Names { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> Hints { get; set; } = Array.Empty<string>();
    public bool FromDescription { get; set; }
    internal IReadOnlyList<string> TypeNames { get; set; } = Array.Empty<string>();
}
