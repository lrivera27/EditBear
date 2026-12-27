namespace EditBear.Refactoring;

public class AdvanceRefactoringRequest
{
    public required RefactoringProject Project { get; set; }
    public required RefactoringStepResult Step { get; set; }
}
