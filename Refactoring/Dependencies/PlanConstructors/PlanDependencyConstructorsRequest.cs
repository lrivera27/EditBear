namespace EditBear.Refactoring;

public class PlanDependencyConstructorsRequest :
    ICombinedRequest<ResolveDependencyResult, ParseDependencyResult, PlanDependencyConstructorsRequest>
{
    public required RefactoringProject Project { get; set; }
    public required ResolveDependencyResult Dependency { get; set; }
    public int? Position { get; set; }
    public string? Documentation { get; set; }

    public static PlanDependencyConstructorsRequest From(ResolveDependencyResult dependency, ParseDependencyResult options)
    {
        return new PlanDependencyConstructorsRequest
        {
            Project = options.Selection.Project,
            Dependency = dependency,
            Position = options.Position,
            Documentation = options.Documentation
        };
    }
}
