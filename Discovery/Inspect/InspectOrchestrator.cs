namespace EditBear.Discovery.Inspect;

public class InspectOrchestrator(
    ReadInspectionSourceUseCase readSource,
    ReadInspectionSectionsUseCase readSections) : IOrchestrator<InspectionRequest, InspectionResult>
{
    public Result<InspectionResult> Orchestrate(InspectionRequest request)
    {
        // Read the file and index the requested declarations
        var source = readSource.Execute(request);

        // Select excerpts, comments or member bodies in the requested order
        return readSections.Execute(source, request);
    }
}
