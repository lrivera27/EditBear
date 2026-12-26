namespace EditBear.Discovery;

public class DefinitionScan
{
    public Dictionary<string, DefinitionMatches> Matches { get; set; } = [];
    public string? Error { get; set; }
}
