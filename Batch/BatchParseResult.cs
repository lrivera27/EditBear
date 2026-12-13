using EditBear.FileEdits;

namespace EditBear.Batch;

internal class BatchParseResult
{
    public List<IFileEditRequest> Steps { get; set; } = [];
    public string Error { get; set; } = string.Empty;
}
