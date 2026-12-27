namespace EditBear.Editing;

public class FileEditResult
{
    public required EditSource Updated { get; set; }
    public bool Check { get; set; }
    public required List<EditStep> Steps { get; set; }
}
