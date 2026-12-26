namespace EditBear.Refactoring;

public class PlanDependencyConstructorsResult
{
    public required ResolveDependencyResult Signature { get; set; }
    public List<RefactoringEdit> Edits { get; set; } = [];
}
