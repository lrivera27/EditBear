using EditBear.Writing;

namespace EditBear.Editing;

public class ApplyEditingUseCase(SourceWriter writer) : IUseCase<List<SourceChange>, List<WriteOutcome>>
{
    public Result<List<WriteOutcome>> Execute(List<SourceChange> changes)
    {
        // Preserve verified, unverified and failed paths when a late replacement fails
        return writer.ApplyIndependent(changes);
    }
}
