namespace EditBear.Discovery;

public class FocusRequest
{
    public const string Usage = "Usage: focus Name [more terms] [--root directory]. Use 1 to 8 short literals or pipe a short description to focus --task.";
    public const int MaximumTaskLength = 8192;

    public required DirectoryInfo Directory { get; set; }
    public IReadOnlyList<string> Terms { get; set; } = Array.Empty<string>();
    public string? Description { get; set; }

    public DiscoverFilesRequest FileSearch => new()
    {
        Path = Directory.FullName,
        Scope = SourceScope.Checkout
    };
}
