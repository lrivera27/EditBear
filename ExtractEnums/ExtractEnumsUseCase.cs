using EditBear.Batch;

namespace EditBear.ExtractEnums;

public class ExtractEnumsUseCase
{
    public ExtractEnumsResult Execute(ExtractEnumsRequest request)
    {
        var batch = new ExtractEnumBatchRequest
        {
            Steps = [request],
        };

        return Execute(batch);
    }

    public ExtractEnumsResult Execute(ExtractEnumBatchRequest request)
    {
        if (request.Steps.Count == 0)
        {
            return new ExtractEnumsResult { Error = "Supply at least one extraction step." };
        }

        var orchestrator = new BatchOrchestrator();
        var result = orchestrator.Orchestrate(request.Steps, request.Preview);
        return new ExtractEnumsResult
        {
            Error = result.Error,
            FilePaths = result.FilePaths,
            ChangedFilePaths = result.ChangedFilePaths,
        };
    }
}
