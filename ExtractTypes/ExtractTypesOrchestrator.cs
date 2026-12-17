using EditBear.FileEdits;

namespace EditBear.ExtractTypes;

internal class ExtractTypesOrchestrator(
    PlanFileExtractionUseCase planExtraction,
    CSharpTypeExtractor extractor,
    ApplyFileEditsUseCase applyEdits)
{
    public FileEditResult Orchestrate(List<FileExtractionRequest> requests, bool preview)
    {
        var plans = SourceEditBatch.Plan(requests, request =>
            planExtraction.Execute(request, source => extractor.Plan(source, request)));
        foreach (var plan in plans)
        {
            if (plan.Error.Length > 0)
            {
                return new FileEditResult { Error = plan.Error };
            }
        }

        return applyEdits.Execute(plans, preview);
    }
}
