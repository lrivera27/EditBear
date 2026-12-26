namespace EditBear.Discovery.Inspect;

public class InspectOrchestrator(
    ParseInspectionUseCase parseInspection,
    InspectSourcesUseCase inspectSources) : IOrchestrator<List<string>, InspectionResult>
{
    public Result<InspectionResult> Orchestrate(List<string> arguments)
    {
        // Translate the file arguments and options into inspection requests
        var requests = parseInspection.Execute(arguments);

        // Inspect the selected files and members in request order
        return inspectSources.Execute(requests);
    }
}
