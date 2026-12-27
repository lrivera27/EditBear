namespace EditBear.Discovery.Symbols;

public class PrepareLookupResult
{
    public required LookupRequest Request { get; set; }
    public List<string> Paths { get; set; } = [];
    public List<string> LibraryPaths { get; set; } = [];
    public bool ImplicitUsings { get; set; }
    public bool LibraryUsings { get; set; }
}
