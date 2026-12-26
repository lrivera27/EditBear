namespace EditBear.Discovery.Inspect;

public class InspectOrchestrator(
    ParseInspectionUseCase parseInspection,
    InspectSourcesUseCase inspectSources) : IOrchestrator<List<string>, InspectionResult>
{
    public Result<InspectionResult> Orchestrate(List<string> args)
    {
        // Resolve files and options before reading any source
        var requests = parseInspection.Execute(args);

        // Inspect the selected files in request order
        return inspectSources.Execute(requests);
    }
}
