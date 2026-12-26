namespace EditBear.Refactoring;

public class PrepareDependencyReportUseCase(DependencyContextFormatter context)
    : IUseCase<PrepareDependencyReportRequest, PrepareDependencyReportResult>
{
    public Result<PrepareDependencyReportResult> Execute(PrepareDependencyReportRequest request)
    {
        // Show planned source and original callers only for a context request
        var plan = request.Plan;
        var project = request.ContextProject;
        var lines = project == null ? new List<string>() : context.Format(plan, project);

        // Keep constructor and call counts between the source and test examples
        var signature = plan.Signature;
        lines.Add($"Planned constructors: {signature.Targets.Count}, call sites: {plan.Calls}");

        // Distinguish newly created classes from existing dependencies
        var summary = Summary(signature, plan.Calls);
        var report = new PrepareDependencyReportResult
        {
            Edits = plan.Edits,
            Dependency = signature.Created,
            Messages = lines,
            Summary = summary
        };

        return new Result<PrepareDependencyReportResult>.Success(report);
    }

    private string Summary(ResolveDependencyResult signature, int count)
    {
        var name = signature.Type
            .Split('.')
            .Last()
            .Replace("global::", "");
        var calls = count == 1 ? "1 call" : $"{count} calls";

        if (signature.Created == null && signature.Targets.Count == 1)
            return $"added {name} to {signature.Targets.Keys.First().Name} and updated {calls}";

        var action = signature.Created == null ? "wired" : "created and wired";

        return $"{action} {name} into {calls}";
    }
}
