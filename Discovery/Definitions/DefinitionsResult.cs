namespace EditBear.Discovery;

public class DefinitionsResult
{
    public Dictionary<string, DefinitionMatches> Matches { get; set; } = [];
    public string? Error { get; set; }
}
