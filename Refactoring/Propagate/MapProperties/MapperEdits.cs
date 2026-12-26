namespace EditBear.Refactoring;

public class MapperEdits
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public HashSet<string> UsedOverrides { get; set; } = [];
}
