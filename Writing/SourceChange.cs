namespace EditBear.Writing;

public class SourceChange
{
    public required string Path { get; set; }
    public string? EncodingSource { get; set; }
    public string? Original { get; set; }
    public required string Text { get; set; }
}
