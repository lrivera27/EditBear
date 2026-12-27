namespace EditBear.Refactoring;

public class ResolveRefactoringScopeRequest
{
    public required LoadRefactoringResult Sources { get; set; }
    public required List<List<string>> Steps { get; set; }
}
