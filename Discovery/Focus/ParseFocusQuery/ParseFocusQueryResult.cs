namespace EditBear.Discovery;

public class ParseFocusQueryResult
{
    public List<string> Names { get; set; } = [];
    public List<string> Hints { get; set; } = [];
    public bool FromDescription { get; set; }
    internal List<string> TypeNames { get; set; } = [];
}
