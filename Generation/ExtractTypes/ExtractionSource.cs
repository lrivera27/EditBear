namespace EditBear.Generation;

public class ExtractionSource
{
    public string Path { get; set; } = string.Empty;
    // Null selects all eligible declarations except the one named after the file
    public List<string>? Names { get; set; }
}
