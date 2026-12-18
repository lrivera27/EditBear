namespace EditBear.Focus;

internal class FocusExcerpt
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

    // Favor declarations and exact signatures before counting less specific hints
    public double Relevance
    {
        get
        {
            const int typeScore = 7;
            const int declarationScore = 11;
            const int exactFileScore = 5;
            const int maximumHints = 4;
            var specificity = TypeMatches * typeScore + (Declaration ? declarationScore : 0) + (ExactFile ? exactFileScore : 0);
            var mentions = 2 * (NameMatches.Count + Matches.Count) + Math.Min(Hints.Count, maximumHints);
            return specificity + mentions + (Member ? 1 : -3) + Weight;
        }
    }
}
