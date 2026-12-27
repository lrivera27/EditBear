namespace EditBear.Discovery.Symbols;

public class SelectorMatches
{
    public required string Selector { get; set; }
    public int? MemberCount { get; set; }
    public int Count { get; set; }
    public bool IsPartial { get; set; }
    public List<SourceMatch> Hits { get; set; } = [];
}
