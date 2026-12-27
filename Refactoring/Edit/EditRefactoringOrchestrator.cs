using EditBear.Editing;

namespace EditBear.Refactoring;

public class EditRefactoringOrchestrator(
    ParseEditingUseCase parseEditing,
    PlanEditingUseCase planEditing,
    PrepareEditStepUseCase prepareStep) : IOrchestrator<EditRefactoringRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Orchestrate(EditRefactoringRequest request)
    {
        // Interpret file arguments relative to the selected refactoring root
        var parsed = parseEditing.Execute(request.Input);

        // Apply the edit groups to the current sources in argument order
        var planned = planEditing.Execute(parsed, request.Sources);

        // Retain the edited texts and any requested checks for the combined plan
        return prepareStep.Execute(planned, parsed);
    }
}
