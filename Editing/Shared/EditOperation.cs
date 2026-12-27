namespace EditBear.Editing;

public class EditOperation
{
    public string Option { get; set; } = "";
    public List<string> Values { get; set; } = [];
    public List<int> Counts { get; set; } = [];
    public string? Selector { get; set; }
    public List<int> MethodCounts { get; set; } = [];
    public string? Position { get; set; }
    public bool Member => Option is "--add-method" or "--add-dependency" or "--inject" or "--properties" or "--property";
    public bool Comment => Option == "--replace-comment";
    public bool Extraction => Option is "--extract" or "--extract-lines";
    public bool Local => Option == "--rename" || Extraction;
    public bool Pattern => Selector?.Split('(')[0].IndexOfAny(['?', '*']) >= 0;

    public int? ExpectedMethods(int index) => Expected(MethodCounts, index);

    public int? ExpectedMatches(int index) => Expected(Counts, index);

    private int? Expected(List<int> counts, int index)
    {
        if (counts.Count == 0)
            return null;

        return counts[counts.Count == 1 ? 0 : index];
    }
}
