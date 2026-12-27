namespace EditBear.Editing;

public class LoadEditGraphRequest :
    ICombinedRequest<ReadEditProjectResult, ProjectLibraries, LoadEditGraphRequest>
{
    public required ReadEditProjectResult Project { get; set; }
    public required ProjectLibraries Libraries { get; set; }

    public static LoadEditGraphRequest From(ReadEditProjectResult project, ProjectLibraries libraries) =>
        new LoadEditGraphRequest { Project = project, Libraries = libraries };
}
