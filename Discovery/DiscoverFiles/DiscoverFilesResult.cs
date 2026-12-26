namespace EditBear.Discovery;

public class DiscoverFilesResult<TRequest> where TRequest : IFileSearch
{
    public required TRequest Request { get; set; }
    public required IEnumerable<FileInfo> Files { get; set; }
}
