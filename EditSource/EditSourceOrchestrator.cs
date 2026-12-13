using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class EditSourceOrchestrator
{
    public FileEditResult Orchestrate(
        IReadOnlyList<EditSourceGroup> groups,
        bool preview,
        out List<EditSourceRequest> requests)
    {
        requests = new ResolveEditTargetsUseCase().Execute(groups, out var error);
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        return new ApplyFileEditsUseCase().Execute(requests, preview, new PlanSourceChangesUseCase().Execute);
    }
}
