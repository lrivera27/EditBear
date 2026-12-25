namespace EditBear.Discovery;

internal class FocusBatchResult
{
    // A null entry marks unsupported encoding. An empty list means the file had no matches
    public List<FocusExcerpt>?[] Matches { get; set; } = [];
    public string? Error { get; set; }
}
