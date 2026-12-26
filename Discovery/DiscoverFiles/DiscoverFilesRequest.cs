namespace EditBear.Discovery;

public class DiscoverFilesRequest : IFileSearch
{
    public required string ScanPath { get; set; }
    public required SourceScope ScanScope { get; set; }
    public bool ExcludeTests { get; set; }
}
