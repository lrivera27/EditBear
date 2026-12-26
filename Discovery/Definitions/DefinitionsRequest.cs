namespace EditBear.Discovery;

public class DefinitionsRequest : IFileSearch
{
    public List<string> Names { get; set; } = [];
    public string Path { get; set; } = ".";
    public bool ExcludeTests { get; set; }
    public bool CountOnly { get; set; }
    public string ScanPath => Path;
    public SourceScope ScanScope => SourceScope.Workspace;
}
