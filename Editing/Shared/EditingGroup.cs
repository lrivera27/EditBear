namespace EditBear.Editing;

public class EditingGroup
{
    public List<string> Paths { get; set; } = [];
    public List<EditOperation> Operations { get; set; } = [];
}
