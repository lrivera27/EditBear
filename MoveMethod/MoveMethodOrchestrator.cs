using EditBear.EditSource;
using EditBear.FileEdits;

namespace EditBear.MoveMethod;

internal class MoveMethodOrchestrator(
    PlanMethodRemovalUseCase planRemoval,
    PlanSourceEditUseCase planSourceEdit,
    ApplyFileEditsUseCase applyEdits)
{
    public FileEditResult Orchestrate(MoveMethodRequest request)
    {
        var removal = planRemoval.Execute(request.Source, request.Selector);
        if (removal.Edit.Error.Length > 0)
        {
            return new FileEditResult { Error = removal.Edit.Error };
        }

        var insertion = PlanInsertion(request, removal.Declaration);

        // Use ordered writes so a failed destination never removes the original
        List<FileEditPlan> ordered = [insertion, removal.Edit];
        return applyEdits.Execute(ordered, request.Preview);
    }

    private PlannedSourceEdit PlanInsertion(MoveMethodRequest request, string declaration)
    {
        return planSourceEdit.Execute(request.Destination, text =>
        {
            var newline = FileContent.GetLineBreak(text);
            return CSharpMembers.Add(text, declaration, newline, request.Anchor, request.Before);
        });
    }
}
