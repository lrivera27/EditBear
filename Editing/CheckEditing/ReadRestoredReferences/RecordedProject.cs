namespace EditBear.Editing;

public class RecordedProject
{
    public required string Name { get; set; }
    public Dictionary<string, string> Dependencies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
