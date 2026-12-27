namespace EditBear.Refactoring;

public class ArgumentChanges
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public int Replacements { get; set; }
}
