namespace EditBear.Discovery;

public class FocusCandidate
{
    public required FocusExcerpt Excerpt { get; set; }
    public bool IsTest { get; set; }
    public bool Declaration { get; set; }
    public int Relevance { get; set; }
    public List<string> Matches { get; set; } = [];
    public List<string> Hints { get; set; } = [];
    public List<string> NameMatches { get; set; } = [];
    public List<string> FileMatches { get; set; } = [];
}
