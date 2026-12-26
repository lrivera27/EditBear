namespace EditBear.Discovery;

public class PrepareDefinitionsResult : IFileSearch
{
    public required DefinitionsRequest Request { get; set; }
    public required List<string> DistinctNames { get; set; }
    public string ScanPath => Request.Path;
    public SourceScope ScanScope => SourceScope.Workspace;
    public bool ExcludeTests => Request.ExcludeTests;
}
