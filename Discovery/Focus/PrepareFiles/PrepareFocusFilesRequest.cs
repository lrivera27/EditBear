namespace EditBear.Discovery;

public class PrepareFocusFilesRequest
    : ICombinedRequest<DiscoverFilesResult, FocusRequest, PrepareFocusFilesRequest>
{
    public required DirectoryInfo Directory { get; set; }
    public required IEnumerable<FileInfo> Files { get; set; }

    public static PrepareFocusFilesRequest From(DiscoverFilesResult files, FocusRequest request)
    {
        return new PrepareFocusFilesRequest { Directory = request.Directory, Files = files.Files };
    }
}
