namespace EditBear.Refactoring;

public class AdvanceRefactoringOrchestrator(
    UpdateCompilationUseCase updateCompilation,
    CheckBindingsUseCase checkBindings) : IOrchestrator<AdvanceRefactoringRequest, RefactoringProject>
{
    public Result<RefactoringProject> Orchestrate(AdvanceRefactoringRequest request)
    {
        // Apply the step to a new in-memory compilation
        var updated = updateCompilation.Execute(request);

        // Resolve tracked names again before the next step can use this project
        return checkBindings.Execute(updated, request);
    }
}
