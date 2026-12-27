using EditBear.Writing;

namespace EditBear.Editing;

public class PlanEditingRequest : ICombinedRequest<EditingRequest, List<SourceChange>, PlanEditingRequest>
{
    public List<EditingGroup> Groups { get; set; } = [];
    public bool Check { get; set; }
    public List<SourceChange>? Sources { get; set; }

    public static PlanEditingRequest From(EditingRequest request, List<SourceChange> sources)
    {
        return new PlanEditingRequest
        {
            Groups = request.Groups,
            Check = request.Check || request.ProjectReferences,
            Sources = sources
        };
    }
}
