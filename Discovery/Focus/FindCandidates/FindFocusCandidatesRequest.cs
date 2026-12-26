namespace EditBear.Discovery;

public class FindFocusCandidatesRequest
    : ICombinedRequest<ParseFocusQueryResult, DiscoverFilesResult, FindFocusCandidatesRequest>
{
    public required DirectoryInfo Directory { get; set; }
    public required FocusTerms Terms { get; set; }
    public required IEnumerable<FileInfo> Files { get; set; }

    public static FindFocusCandidatesRequest From(ParseFocusQueryResult query, DiscoverFilesResult files)
    {
        return new FindFocusCandidatesRequest
        {
            Directory = query.Directory,
            Terms = query.Terms,
            Files = files.Files
        };
    }
}
