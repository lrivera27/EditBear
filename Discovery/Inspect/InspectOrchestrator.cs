namespace EditBear.Discovery.Inspect;

public class InspectOrchestrator(
    ParseInspectionUseCase parseInspection,
    InspectSourcesUseCase inspectSources) : IOrchestrator<List<string>, InspectionResult>
{
    public Result<InspectionResult> Orchestrate(List<string> args)
    {
        // Resolve files and options before reading any source
        var plan = parseInspection.Execute(args);

        if (plan.Error != null)
        {
            return new Result<InspectionResult>.Failure(plan.Error);
        }

        // Inspect the selected files in request order
        return inspectSources.Execute(plan.Requests);
    }
}
