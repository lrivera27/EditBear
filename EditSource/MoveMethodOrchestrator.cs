using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class MoveMethodOrchestrator
{
    public FileEditResult Orchestrate(string source, string selector, string destination, bool preview)
    {
        var planner = new PlanSourceEditUseCase();
        var declaration = string.Empty;
        var removal = planner.Execute(source, text => CSharpMethod.Remove(text, selector, out declaration));
        if (removal.Error.Length > 0)
        {
            return new FileEditResult { Error = removal.Error };
        }

        var insertion = planner.Execute(destination, text =>
            CSharpMembers.Add(text, declaration, PlanSourceChangesUseCase.GetLineBreak(text)));

        // Use ordered writes so a failed destination never removes the original
        List<FileEditPlan> ordered = [insertion, removal];
        return new ApplyFileEditsUseCase().Execute(ordered, preview);
    }
}
