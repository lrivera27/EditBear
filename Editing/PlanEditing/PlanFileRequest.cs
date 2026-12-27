using EditBear.Writing;

namespace EditBear.Editing;

public class PlanFileRequest
{
    public required SourceChange File { get; set; }
    public required BindingScope Scope { get; set; }
    public required List<EditOperation> Operations { get; set; }
    public int FileIndex { get; set; }
    public int PreviousSteps { get; set; }
    public bool Check { get; set; }
}
