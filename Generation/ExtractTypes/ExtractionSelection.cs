namespace EditBear.Generation;

public class ExtractionSelection
{
    public required string Path { get; set; }
    public required string Text { get; set; }
    public required string Header { get; set; }
    public bool Enums { get; set; }
    public List<ExtractionTarget> Targets { get; set; } = [];
}
