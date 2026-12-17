using EditBear.FileEdits;

namespace EditBear.ManageFiles;

internal class SourceFileOrchestrator(
    PlanFileRemovalUseCase planRemoval,
    ApplyFileEditsUseCase applyEdits)
{
    public FileEditResult Orchestrate(List<string> sources, string? destination, bool preview)
    {
        var plans = SourceEditBatch.Plan(sources, source => planRemoval.Execute(source, destination));
        foreach (var plan in plans)
        {
            if (plan.Error.Length > 0)
            {
                return new FileEditResult { Error = plan.Error };
            }
        }

        return applyEdits.Execute(plans, preview);
    }
}
