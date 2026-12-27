namespace EditBear.Refactoring;

public class RefactoringStepRequest
{
    public required RefactoringProject Project { get; set; }
    public required List<string> Arguments { get; set; }
    public bool Apply { get; set; }
}
