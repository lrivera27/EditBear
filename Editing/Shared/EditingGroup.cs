namespace EditBear.Editing;

public class EditingGroup
{
    public List<string> Paths { get => field ??= []; set; }
    public List<EditOperation> Operations { get => field ??= []; set; }
}
