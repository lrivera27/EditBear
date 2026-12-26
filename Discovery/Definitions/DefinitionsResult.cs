namespace EditBear.Discovery;

public class DefinitionsResult
{
    public required DefinitionsRequest Query { get; set; }
    public required Dictionary<string, DefinitionMatches> Matches { get; set; }
}
