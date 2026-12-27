namespace EditBear.Editing;

public class EditStep
{
    public required EditOperation Operation { get; set; }
    public required string Path { get; set; }
    public int Number { get; set; }
    public int Count { get; set; }
    public IReadOnlyList<MethodMatch> Methods { get; set; } = Array.Empty<MethodMatch>();
}
