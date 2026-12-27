namespace EditBear.Editing;

public class ProjectLibraries
{
    public List<string> Siblings { get; set; } = [];
    public Dictionary<string, ProjectLibraries> RestoredProjects { get; set; } = new(SourcePaths.Comparer);
    public List<string> Imports { get; set; } = [];
    public List<string> Libraries { get; set; } = [];
    public string? Framework { get; set; }
    public bool IncludesFramework { get; set; }
}
