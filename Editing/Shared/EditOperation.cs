namespace EditBear.Editing;

public class EditOperation
{
    public string Option { get; set; } = "";
    public IReadOnlyList<string> Values { get; set; } = Array.Empty<string>();
    public IReadOnlyList<int> Counts { get; set; } = Array.Empty<int>();
    public string? Selector { get; set; }
    public IReadOnlyList<int> MethodCounts { get; set; } = Array.Empty<int>();
    public string? Position { get; set; }
    public bool Member => Option is "--add-method" or "--add-dependency" or "--inject" or "--properties" or "--property";
    public bool Comment => Option == "--replace-comment";
    public bool Extraction => Option is "--extract" or "--extract-lines";
    public bool Local => Option == "--rename" || Extraction;

    public bool Pattern
    {
        get
        {
            var selector = Selector.AsSpan();
            var open = selector.IndexOf('(');
            var name = open < 0 ? selector : selector[..open];

            return name.IndexOfAny('?', '*') >= 0;
        }
    }

    public int? ExpectedMethods(int index) => Expected(MethodCounts, index);

    public int? ExpectedMatches(int index) => Expected(Counts, index);

    private int? Expected(IReadOnlyList<int> counts, int index)
    {
        if (counts.Count == 0)
            return null;

        return counts[counts.Count == 1 ? 0 : index];
    }
}
