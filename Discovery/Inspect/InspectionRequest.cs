namespace EditBear.Discovery.Inspect;

public class InspectionRequest
{
    public string Path { get; set; } = "";
    public IReadOnlyList<string> Names { get; set; } = Array.Empty<string>();
    public string? Around { get; set; }
    public bool Comments { get; set; }
    public bool Outline { get; set; }
    public bool Overloads { get; set; }
    public bool Field { get; set; }
    public bool Constructor { get; set; }

    public bool IsFileExcerpt => Around != null && Names.Count == 0;
}
