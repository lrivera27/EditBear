namespace EditBear.Discovery.Symbols;

public class PrepareLookupRequest
    : ICombinedRequest<DiscoverFilesResult, LookupRequest, PrepareLookupRequest>
{
    public required IEnumerable<FileInfo> Files { get; set; }
    public required LookupRequest Request { get; set; }

    public static PrepareLookupRequest From(DiscoverFilesResult files, LookupRequest request)
    {
        return new PrepareLookupRequest { Files = files.Files, Request = request };
    }
}
