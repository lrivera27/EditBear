namespace EditBear.Discovery;

public class FocusResult
{
    public string? Error { get; set; }
    public List<FocusExcerpt> Matches { get; set; } = [];
    public int SkippedCount { get; set; }
    public string? FirstSkippedFile { get; set; }
}
