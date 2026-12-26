namespace EditBear.Discovery;

public class ReadProjectsRequest
    : ICombinedRequest<DiscoverFilesResult, DiscoverFilesRequest, ReadProjectsRequest>
{
    public required string WorkspacePath { get; set; }
    public required IEnumerable<FileInfo> Files { get; set; }

    public static ReadProjectsRequest From(DiscoverFilesResult files, DiscoverFilesRequest workspace)
    {
        return new ReadProjectsRequest { WorkspacePath = workspace.Path, Files = files.Files };
    }
}
