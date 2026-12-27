namespace EditBear.Discovery;

public class FocusCandidate
{
    public required FocusExcerpt Excerpt { get; set; }
    public bool IsTest { get; set; }
    public bool Declaration { get; set; }
    public int Relevance { get; set; }
    public IReadOnlyList<string> Matches { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> Hints { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> NameMatches { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> FileMatches { get; set; } = Array.Empty<string>();
}
