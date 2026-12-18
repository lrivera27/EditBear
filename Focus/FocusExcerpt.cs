namespace EditBear.Focus;

internal class FocusExcerpt
{
    public string Path { get; set; } = string.Empty;
    public int FirstLine { get; set; }
    public int LastLine { get; set; }
    public string Text { get; set; } = string.Empty;
    public string Context { get; set; } = string.Empty;
    public int HintMatches { get; set; }
    public bool IsTest { get; set; }
    public bool Member { get; set; }
    public bool Declaration { get; set; }
    public int FileMatches { get; set; }
    public int NameMatches { get; set; }
    public List<string> Matches { get; set; } = [];
}
