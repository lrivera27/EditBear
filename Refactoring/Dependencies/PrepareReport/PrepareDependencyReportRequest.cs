namespace EditBear.Refactoring;

public class PrepareDependencyReportRequest :
    ICombinedRequest<PlanDependencyResult, ParseDependencyResult, PrepareDependencyReportRequest>
{
    public required PlanDependencyResult Plan { get; set; }
    public RefactoringProject? ContextProject { get; set; }

    public static PrepareDependencyReportRequest From(PlanDependencyResult plan, ParseDependencyResult options)
    {
        return new PrepareDependencyReportRequest
        {
            Plan = plan,
            ContextProject = options.Context ? options.Selection.Project : null
        };
    }
}
