using EditBear.Writing;

namespace EditBear.Editing;

public class CheckEditProjectsRequest :
    ICombinedRequest<List<EditProject>, ResolveEditProjectsRequest, CheckEditProjectsRequest>
{
    public List<EditProject> Projects { get; set; } = [];
    public List<SourceChange> Changes { get; set; } = [];

    public static CheckEditProjectsRequest From(List<EditProject> projects, ResolveEditProjectsRequest request)
    {
        return new CheckEditProjectsRequest { Projects = projects, Changes = request.Changes };
    }
}
