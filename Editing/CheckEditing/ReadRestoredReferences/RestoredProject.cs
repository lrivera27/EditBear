namespace EditBear.Editing;

public class RestoredProject
{
    public required ProjectLibraries Libraries { get; set; }
    public List<string> Direct { get; set; } = [];
    public Dictionary<string, RecordedProject> Recorded { get; set; } = new(SourcePaths.Comparer);
    public Dictionary<string, string> PublicPackages { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
