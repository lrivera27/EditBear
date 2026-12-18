namespace EditBear.Refactor;

internal class RenameRequest : IRefactorStep
{
    public string Selector { get; set; } = string.Empty;
    public RenamePattern? Pattern { get; set; }
    public string NewName { get; set; } = string.Empty;
}
