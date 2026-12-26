namespace EditBear.Discovery;

internal class FocusCandidates
{
    public List<FocusExcerpt> Implementation { get; } = [];
    public List<FocusExcerpt> Tests { get; } = [];
    public int SkippedCount { get; set; }
    public string? FirstSkippedFile { get; set; }
    public string? Error { get; set; }
}
