namespace EditBear.Discovery;

public class DefinitionMatches
{
    public int Count { get; set; }
    public List<SourceMatch> Locations { get => field ??= []; set; }
}
