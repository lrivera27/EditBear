namespace EditBear.Editing;

public class EditingRequest
{
    public bool Apply { get; set; }
    public bool Diff { get; set; }
    public bool MissingMode { get; set; }
    public bool Details { get; set; }
    public bool Compact { get; set; }
    public bool Check { get; set; }
    public bool Format { get; set; }
    public bool ProjectReferences { get; set; }
    public List<EditingGroup> Groups { get; set; } = [];
}
