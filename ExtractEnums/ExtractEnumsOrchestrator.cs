using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

internal class ExtractEnumsOrchestrator(
    PlanFileExtractionUseCase planExtraction,
    CSharpEnumExtractor extractor,
    ApplyFileEditsUseCase applyEdits)
{
    public FileEditResult Orchestrate(List<FileExtractionRequest> requests, bool preview)
    {
        var plans = new List<FileEditPlan>(requests.Count);
        foreach (var request in requests)
        {
            var plan = planExtraction.Execute(request, source => extractor.Plan(source, request.Names));
            if (plan.Error.Length > 0)
            {
                return new FileEditResult { Error = plan.Error };
            }

            plans.Add(plan);
        }

        return applyEdits.Execute(plans, preview, rejectUnmappedDevicePaths: false);
    }
}
