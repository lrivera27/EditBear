namespace EditBear.Refactor;

internal class RenameRequest : IRefactorStep
{
    public string Selector { get; set; } = string.Empty;
    public string NewName { get; set; } = string.Empty;
}
