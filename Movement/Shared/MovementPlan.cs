using EditBear.Writing;

namespace EditBear.Movement;

public class MovementPlan
{
    public List<SourceChange> Changes { get; } = [];
    public Dictionary<string, byte[]> Removals { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? CopyDestination { get; set; }
    public string Action { get; set; } = string.Empty;

    public void Replace(string path, string original, string text)
    {
        if (original != text)
        {
            Changes.Add(new SourceChange { Path = path, Original = original, Text = text });
        }
    }

    public void Create(string source, string path, string text)
    {
        Changes.Add(new SourceChange { Path = path, EncodingSource = source, Text = text });
    }
}

