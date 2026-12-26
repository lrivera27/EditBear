using System.Collections.ObjectModel;

namespace EditBear.Writing;

public class SourceChange
{
    public required string Path { get; set; }
    public string? EncodingSource { get; set; }
    public string? Original { get; set; }
    public required string Text { get; set; }
    public IReadOnlyDictionary<string, string> RequiredFiles { get; set; } = ReadOnlyDictionary<string, string>.Empty;
}
