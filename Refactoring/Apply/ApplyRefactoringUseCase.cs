using EditBear.Writing;

namespace EditBear.Refactoring;

public class ApplyRefactoringUseCase(SourceWriter writer) : IUseCase<List<SourceChange>, List<WriteOutcome>>
{
    public Result<List<WriteOutcome>> Execute(List<SourceChange> changes)
    {
        // Stop dependent writes at the first failure and verify each replacement
        return writer.Apply(changes);
    }
}
