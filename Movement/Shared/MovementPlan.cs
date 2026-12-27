using EditBear.Writing;

namespace EditBear.Movement;

public class MovementPlan
{
    public List<SourceChange> Changes { get; set; } = [];
    public List<Removal> Removals { get; set; } = [];
    public string? CopyDestination { get; set; }
    public List<string> MethodNames { get; set; } = [];
}
