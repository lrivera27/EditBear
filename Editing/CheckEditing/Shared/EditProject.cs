using EditBear.Writing;

namespace EditBear.Editing;

public class EditProject
{
    public List<SourceChange> Targets { get; set; } = [];
    public required DirectoryInfo Directory { get; set; }
    public string? Project { get; set; }
    public bool RequireRestoredReferences { get; set; }
}
