namespace EditBear.Refactoring;

public class DeclarePropertiesResult
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public List<string> Names { get; set; } = [];
}
