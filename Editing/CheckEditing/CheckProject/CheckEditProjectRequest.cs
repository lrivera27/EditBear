namespace EditBear.Editing;

public class CheckEditProjectRequest :
    ICombinedRequest<ReadEditProjectResult, ProjectLibraries, CheckEditProjectRequest>
{
    public required ReadEditProjectResult Project { get; set; }
    public required ProjectLibraries Libraries { get; set; }

    public static CheckEditProjectRequest From(ReadEditProjectResult project, ProjectLibraries libraries) =>
        new CheckEditProjectRequest { Project = project, Libraries = libraries };
}
