using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

public class ExtractEnumsUseCase
{
    private readonly PlanEnumExtractionUseCase _planEnums;
    private readonly ApplyFileEditsUseCase _applyEdits;

    public ExtractEnumsUseCase()
    {
        var planSourceEdit = new PlanSourceEditUseCase();
        var planExtraction = new PlanFileExtractionUseCase(planSourceEdit);
        var extractor = new CSharpEnumExtractor();
        _planEnums = new PlanEnumExtractionUseCase(planExtraction, extractor);
        _applyEdits = ApplyFileEditsUseCase.Create();
    }

    public FileEditResult Execute(ExtractEnumsRequest request)
    {
        return Execute([request], preview: false);
    }

    internal FileEditResult Execute(List<ExtractEnumsRequest> requests, bool preview)
    {
        var plans = requests.Select(_planEnums.Execute);
        return _applyEdits.Execute<FileEditPlan>(plans, preview, rejectUnmappedDevicePaths: false);
    }
}
