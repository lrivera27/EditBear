namespace EditBear.EditSource;

internal class EditSourceRequest
{
    public string SourcePath { get; set; } = string.Empty;
    public List<SourceChange> Changes { get; set; } = [];
}
