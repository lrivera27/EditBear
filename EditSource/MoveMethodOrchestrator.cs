using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class MoveMethodOrchestrator
{
    public FileEditResult Orchestrate(MoveMethodRequest request)
    {
        var planner = new PlanSourceEditUseCase();
        var declaration = string.Empty;
        var removal = planner.Execute(request.Source, text => CSharpMethod.Remove(text, request.Selector, out declaration));
        if (removal.Error.Length > 0)
        {
            return new FileEditResult { Error = removal.Error };
        }

        var insertion = planner.Execute(request.Destination, text =>
            CSharpMembers.Add(text, declaration, PlanSourceChangesUseCase.GetLineBreak(text), request));

        // Use ordered writes so a failed destination never removes the original
        List<FileEditPlan> ordered = [insertion, removal];
        return new ApplyFileEditsUseCase().Execute(ordered, request.Preview);
    }
}
