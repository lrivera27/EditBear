using EditBear.Writing;

namespace EditBear.Movement;

public class CommitMovementResult
{
    public List<WriteOutcome> Writes { get; set; } = [];
    public List<string> Removed { get; set; } = [];
}
