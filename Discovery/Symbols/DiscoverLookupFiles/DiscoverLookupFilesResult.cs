namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesResult
{
    public required LookupRequest Request { get; init; }
    public List<string> Paths { get; init; } = [];
}
