namespace EditBear.Discovery.Symbols;

public class LookupResult
{
    public List<SelectorMatches> Matches { get; set; } = [];
    public bool Callers { get; set; }
}
