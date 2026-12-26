namespace EditBear.Discovery.Inspect;

public class InspectionSection
{
    public required InspectionKind Kind { get; set; }
    public string Text { get; set; } = string.Empty;
    public int FirstLine { get; set; }
    public int LastLine { get; set; }
    public int Depth { get; set; }
}
