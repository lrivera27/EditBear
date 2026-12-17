namespace EditBear.ManageFiles;

internal class SourceFileArguments
{
    public List<string> Sources { get; set; } = [];
    public string? Destination { get; set; }
    public bool IsMove => Destination != null;
    public bool Preview { get; set; }
    public string Error { get; set; } = string.Empty;
}
