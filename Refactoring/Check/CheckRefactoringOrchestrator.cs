using EditBear.Editing;

namespace EditBear.Refactoring;

public class CheckRefactoringOrchestrator(
    CheckRefactoringUseCase checkRefactoring,
    CheckFormattingUseCase checkFormatting) : IOrchestrator<CheckRefactoringRequest, CheckRefactoringResult>
{
    public Result<CheckRefactoringResult> Orchestrate(CheckRefactoringRequest request)
    {
        // Require a nonempty plan without new compiler errors
        var plan = checkRefactoring.Execute(request);

        if (plan is not Result<CheckRefactoringResult>.Success { Value: var changes })
            return plan;

        // Reject any new formatting defects before preview or apply
        var formatting = checkFormatting.Execute(changes.Formatting);

        if (formatting is not Result<Unit>.Success { })
            return formatting.PropagateFailure<CheckRefactoringResult>();

        return plan;
    }
}
