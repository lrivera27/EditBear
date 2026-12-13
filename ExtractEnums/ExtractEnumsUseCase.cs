using EditBear.Batch;
using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

public class ExtractEnumsUseCase
{
    public FileEditResult Execute(ExtractEnumsRequest request)
    {
        return new BatchOrchestrator().Orchestrate([request], preview: false);
    }
}
