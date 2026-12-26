namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesResult
{
    public required LookupRequest Request { get; init; }
    public List<string> Paths { get; init; } = [];
    public List<string> LibraryPaths { get; init; } = [];
    public bool ImplicitUsings { get; set; }
    public bool LibraryUsings { get; set; }
}
