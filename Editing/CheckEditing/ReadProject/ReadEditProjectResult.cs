using EditBear.Writing;

namespace EditBear.Editing;

public class ReadEditProjectResult
{
    public required List<SourceChange> Sources { get; set; }
    public required List<SourceChange> Changes { get; set; }
    public bool Strict { get; set; }
    public string? SnapshotProject { get; set; }
}
