using EditBear.FileEdits;

namespace EditBear.ManageFiles;

internal class SourceFileOrchestrator(
    PlanFileRemovalUseCase planRemoval,
    ApplyFileEditsUseCase applyEdits)
{
    public FileEditResult Orchestrate(List<string> sources, string? destination, bool preview)
    {
        var plans = planRemoval.Execute(sources, destination);
        if (plans.Error != null)
        {
            return new FileEditResult { Error = plans.Error };
        }

        return applyEdits.Execute(plans.Edits, preview);
    }
}
