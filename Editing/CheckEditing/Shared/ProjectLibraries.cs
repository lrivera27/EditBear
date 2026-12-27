namespace EditBear.Editing;

public class ProjectLibraries
{
    public List<string> Siblings { get; set; } = [];
    public List<string> Imports { get; set; } = [];
    public List<string> Libraries { get; set; } = [];
    public string? Framework { get; set; }
    public bool IncludesFramework { get; set; }
}
