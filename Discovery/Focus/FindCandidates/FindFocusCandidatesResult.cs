namespace EditBear.Discovery;

public class FindFocusCandidatesResult
{
    public List<FocusCandidate> Implementation { get; set; } = [];
    public List<FocusCandidate> Tests { get; set; } = [];
    public int SkippedCount { get; set; }
    public string? FirstSkippedFile { get; set; }
    public bool FromDescription { get; set; }
}
