namespace EditBear.Editing;

public class EditOperation
{
    public string Option { get; set; } = "";
    public List<string> Values { get; set; } = [];
    public List<int> Counts { get; set; } = [];
    public string? Selector { get; set; }
    public List<int> MethodCounts { get; set; } = [];
    public int Total { get; set; }
    public bool Pattern => Selector?.Split('(')[0].IndexOfAny(['?', '*']) >= 0;
    public int? Expected(List<int> counts, int index) => counts.Count == 0 ? null : counts[counts.Count == 1 ? 0 : index];
}
