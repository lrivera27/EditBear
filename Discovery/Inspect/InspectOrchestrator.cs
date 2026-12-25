namespace EditBear.Discovery.Inspect;

public class InspectOrchestrator(
    ParseInspectionUseCase parseInspection,
    InspectSourcesUseCase inspectSources)
{
    public InspectionResult Orchestrate(List<string> args)
    {
        var plan = parseInspection.Execute(args);
        if (plan.Error != null)
        {
            return new InspectionResult { Error = plan.Error };
        }

        return inspectSources.Execute(plan.Requests);
    }
}
