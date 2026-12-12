namespace EditBear.FileEdits;

internal class SourceEditContent
{
    public string RemainingSource { get; set; } = string.Empty;
    public Dictionary<string, string> Sources { get; set; } = new(StringComparer.Ordinal);
    public string Error { get; set; } = string.Empty;
}
