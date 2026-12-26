namespace EditBear.Discovery.Inspect;

public class InspectOrchestrator(
    ReadInspectionSourceUseCase readSource,
    IndexInspectionSourceUseCase indexSource,
    ReadInspectionExcerptUseCase readExcerpt,
    ReadInspectionSectionsUseCase readSections) : IOrchestrator<InspectionRequest, InspectionResult>
{
    public Result<InspectionResult> Orchestrate(InspectionRequest request)
    {
        // Decode the file and validate syntax when a declaration is needed
        var source = readSource.Execute(request);

        if (request.IsFileExcerpt)
            // Search raw text even when the file has syntax errors
            return readExcerpt.Execute(source, request);

        // Index the requested declarations and outline
        var index = indexSource.Execute(source, request);

        if (request.Around != null)
            // Limit the literal search to the named member
            return readExcerpt.Execute(index, request);

        // Collect the outline, comments or member bodies in selector order
        return readSections.Execute(index, request);
    }
}
