namespace EditBear.EditSource;

internal class EditSourceGroup
{
    public List<string> Paths { get; set; } = [];
    public List<SourceChange> Changes { get; set; } = [];
}
