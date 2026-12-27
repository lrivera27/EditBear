using EditBear.Writing;

namespace EditBear.Editing;

public class EditProject
{
    public required List<SourceChange> Changes { get; set; }
    public List<SourceChange> Targets { get; set; } = [];
    public required DirectoryInfo Directory { get; set; }
    public required ReadRestoredReferencesRequest References { get; set; }
}
