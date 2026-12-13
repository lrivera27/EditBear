using EditBear.EditSource;
using EditBear.FileEdits;

namespace EditBear.MoveMethod;

internal class MoveMethodOrchestrator
{
    public FileEditResult Orchestrate(MoveMethodRequest request)
    {
        var removal = new PlanMethodRemovalUseCase().Execute(request.Source, request.Selector, out var declaration);
        if (removal.Error.Length > 0)
        {
            return new FileEditResult { Error = removal.Error };
        }

        var insertion = new PlanSourceEditUseCase().Execute(request.Destination, text =>
        {
            var newline = FileContent.GetLineBreak(text);
            return CSharpMembers.Add(text, declaration, newline, request.Anchor, request.Before);
        });

        // Use ordered writes so a failed destination never removes the original
        List<FileEditPlan> ordered = [insertion, removal];
        return new ApplyFileEditsUseCase().Execute(ordered, request.Preview);
    }
}
