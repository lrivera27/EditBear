namespace EditBear.Editing;

public class EditProjectGraph
{
    public required ProjectSources Root { get; set; }
    public required Dictionary<string, ProjectSources> Libraries { get; set; }
    public bool Strict { get; set; }
}
