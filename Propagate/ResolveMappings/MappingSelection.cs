using EditBear.Refactor;

namespace EditBear.Propagate;

internal class MappingSelection
{
    public PropagateRequest? Request { get; set; }
    public RefactorProject? Project { get; set; }
    public string Error { get; set; } = string.Empty;
}
