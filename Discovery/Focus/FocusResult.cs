namespace EditBear.Discovery;

public class FocusResult
{
    public List<FocusExcerpt> Matches { get; set; } = [];
    public int SkippedCount { get; set; }
    public string? FirstSkippedFile { get; set; }
}
