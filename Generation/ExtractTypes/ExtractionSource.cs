namespace EditBear.Generation;

public class ExtractionSource
{
    public required string Path { get; set; }
    public bool Enums { get; set; }

    // Null selects all eligible declarations except the one named after the file
    public List<string>? Names { get; set; }
}
