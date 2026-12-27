namespace EditBear.Discovery;

public class FindFocusCandidatesRequest
    : ICombinedRequest<ParseFocusQueryResult, IEnumerable<FocusFile>, FindFocusCandidatesRequest>
{
    public required ParseFocusQueryResult Query { get; set; }
    public required IEnumerable<FocusFile> Files { get; set; }

    public static FindFocusCandidatesRequest From(ParseFocusQueryResult query, IEnumerable<FocusFile> files)
    {
        return new FindFocusCandidatesRequest { Query = query, Files = files };
    }
}
