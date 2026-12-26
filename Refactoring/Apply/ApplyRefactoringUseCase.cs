using EditBear.Writing;

namespace EditBear.Refactoring;

public class ApplyRefactoringUseCase(SourceWriter writer) : IUseCase<List<SourceChange>, List<SourceChange>>
{
    public Result<List<SourceChange>> Execute(List<SourceChange> changes)
    {
        // Stop dependent writes at the first failure and verify each replacement
        var error = writer.Apply(changes);

        return Result<List<SourceChange>>.FromValidation(changes, error);
    }
}
