namespace EditBear.Discovery;

public class FocusExcerpt
{
    public string Path { get; set; } = string.Empty;
    public int FirstLine { get; set; }
    public int LastLine { get; set; }
    public string Text { get; set; } = string.Empty;
    public string? TestType { get; set; }
    public IReadOnlyList<string> Imports { get; set; } = Array.Empty<string>();
}
