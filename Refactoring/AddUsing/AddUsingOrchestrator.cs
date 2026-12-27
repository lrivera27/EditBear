namespace EditBear.Refactoring;

public class AddUsingOrchestrator(
    ResolveMissingTypeUseCase resolveMissingType,
    AddUsingUseCase addUsing) : IOrchestrator<RefactoringStepRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Orchestrate(RefactoringStepRequest request)
    {
        // Match the current diagnostics to one accessible type
        var missing = resolveMissingType.Execute(request);

        // Insert the import and record the existing references to check afterward
        return addUsing.Execute(missing, request);
    }
}
