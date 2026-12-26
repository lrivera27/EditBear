namespace EditBear.Discovery;

public class InspectProjectsRequest
    : ICombinedRequest<DiscoverFilesResult, DiscoverFilesRequest, InspectProjectsRequest>
{
    public required DirectoryInfo Root { get; set; }
    public required IEnumerable<FileInfo> Files { get; set; }

    public static InspectProjectsRequest From(DiscoverFilesResult files, DiscoverFilesRequest request)
    {
        return new InspectProjectsRequest
        {
            Root = new DirectoryInfo(request.Path),
            Files = files.Files
        };
    }
}
