namespace EditBear.Refactor;

internal class ProjectLoadResult
{
    public RefactorProject? Project { get; set; }
    public string Error { get; set; } = string.Empty;
}
