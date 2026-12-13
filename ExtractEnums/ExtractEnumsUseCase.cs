using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

public class ExtractEnumsUseCase
{
    public FileEditResult Execute(ExtractEnumsRequest request)
    {
        var plan = new PlanEnumExtractionUseCase().Execute(request);
        return new ApplyFileEditsUseCase().Execute([plan], preview: false, rejectUnmappedDevicePaths: false);
    }
}
