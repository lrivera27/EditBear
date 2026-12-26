namespace EditBear.Discovery;

public class DiscoverFilesRequest
{
    public required string Path { get; set; }
    public required SourceScope Scope { get; set; }
    public bool ExcludeTests { get; set; }
}
