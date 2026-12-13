namespace EditBear.Rename;

internal class RenameRequest
{
    public string Selector { get; set; } = string.Empty;
    public string NewName { get; set; } = string.Empty;
    public string Directory { get; set; } = ".";
    public bool Preview { get; set; }
}
