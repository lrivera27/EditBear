namespace EditBear.Refactoring;

public class PlanDependencyResult
{
    public required ResolveDependencyResult Signature { get; set; }
    public List<RefactoringEdit> Edits { get; set; } = [];
    public int FactoryBlocks { get; set; }
    public List<PlannedFactoryLocation> Factories { get; set; } = [];
    public int Calls { get; set; }
}
