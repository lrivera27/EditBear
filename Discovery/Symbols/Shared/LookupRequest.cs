namespace EditBear.Discovery.Symbols;

public class LookupRequest : IFileSearch
{
    public string Verb { get; set; } = string.Empty;
    public string Path { get; set; } = ".";
    public string? Project { get; set; }
    public int Line { get; set; }
    public int Column { get; set; }
    public bool CountOnly { get; set; }
    public bool ExcludeTests { get; set; }
    public List<string> Selectors { get; set; } = [];

    public bool IsDefinition => Verb == "definition";
    public bool RequiresBinding => IsDefinition || Selectors.Any(name => name.Contains('.'));
    public bool IsNameLookup => !RequiresBinding && Project == null;
    public string ScanPath => IsDefinition ? "." : Path;
    public DirectoryInfo ScanRoot => new(ScanPath);
    public SourceScope ScanScope => RequiresBinding ? SourceScope.Checkout : SourceScope.Workspace;
}
