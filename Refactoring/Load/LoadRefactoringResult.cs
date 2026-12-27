namespace EditBear.Refactoring;

public class LoadRefactoringResult
{
    public required RefactoringProject Project { get; set; }
    public List<string> ProjectPaths { get; set; } = [];
}
