namespace EditBear.Editing;

public class FileEditResult
{
    public required string Text { get; set; }
    public bool Check { get; set; }
    public List<EditStep> Steps { get; set; } = [];
}
