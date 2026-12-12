using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class EditSourceRequest : IFileEditRequest
{
    public string SourcePath { get; set; } = string.Empty;
    public List<SourceChange> Changes { get; set; } = [];
}
