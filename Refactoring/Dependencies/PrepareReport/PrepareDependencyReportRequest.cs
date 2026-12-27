namespace EditBear.Refactoring;

public class PrepareDependencyReportRequest :
    ICombinedRequest<PlanDependencyResult, ReadDependencyContextResult, PrepareDependencyReportRequest>
{
    public required PlanDependencyResult Plan { get; set; }
    public required ReadDependencyContextResult Context { get; set; }

    public static PrepareDependencyReportRequest From(PlanDependencyResult plan, ReadDependencyContextResult context)
    {
        return new PrepareDependencyReportRequest { Plan = plan, Context = context };
    }
}
