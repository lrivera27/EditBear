using EditBear.Writing;

namespace EditBear.Editing;

public class EditingPlan
{
    public List<SourceChange> Changes { get; set; } = [];
    public List<EditGroupResult> Groups { get; set; } = [];
    public HashSet<string> CheckedPaths { get; set; } = new(SourcePaths.Comparer);
}
