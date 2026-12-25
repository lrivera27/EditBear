namespace EditBear.Discovery;

public class FocusExcerpt
{
    public string Path { get; set; } = string.Empty;
    public int FirstLine { get; set; }
    public int LastLine { get; set; }
    public string Text { get; set; } = string.Empty;
    public string Context { get; set; } = string.Empty;
    public int TypeMatches { get; set; }
    public List<string> Hints { get; set; } = [];
    public bool IsTest { get; set; }
    public bool Member { get; set; }
    public bool ExactFile { get; set; }
    public bool Declaration { get; set; }
    public List<string> FileMatches { get; set; } = [];
    public List<string> NameMatches { get; set; } = [];
    public List<string> Matches { get; set; } = [];
    public double Weight { get; set; }
}
