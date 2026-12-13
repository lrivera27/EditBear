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
        var plan = _planEnums.Execute(request);
        return _applyEdits.Execute([plan], preview: false, rejectUnmappedDevicePaths: false);
    }
}
