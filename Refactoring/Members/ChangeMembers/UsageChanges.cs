namespace EditBear.Refactoring;

public class UsageChanges
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public List<BindingCheck> Checks { get; set; } = [];
    public int Calls { get; set; }
    public int Other { get; set; }
    public int Replacements { get; set; }
}
