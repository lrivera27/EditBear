namespace EditBear.Refactoring;

public class DeclarationChanges
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public List<string> Messages { get; set; } = [];
    public int Count { get; set; }
}
