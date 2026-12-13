namespace EditBear.FileEdits;

public class SourceEditContent
{
    internal int FirstLine { get; set; } = 1;
    public string RemainingSource { get; set; } = string.Empty;
    public Dictionary<string, string> Sources { get; set; } = new(StringComparer.Ordinal);
    public string Error { get; set; } = string.Empty;
}
