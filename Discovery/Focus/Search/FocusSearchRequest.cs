namespace EditBear.Discovery;

public class FocusSearchRequest
    : ICombinedRequest<ParseFocusQueryResult, DiscoverFilesResult, FocusSearchRequest>
{
    public required DirectoryInfo Directory { get; set; }
    public required FocusTerms Terms { get; set; }
    public required IEnumerable<FileInfo> Files { get; set; }

    public static FocusSearchRequest From(ParseFocusQueryResult query, DiscoverFilesResult files)
    {
        return new FocusSearchRequest
        {
            Directory = query.Directory,
            Terms = query.Terms,
            Files = files.Files
        };
    }
}
