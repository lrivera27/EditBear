using EditBear.Writing;

namespace EditBear.Editing;

public class EditingOrchestrator(PlanEditingUseCase plan, CheckEditingUseCase check)
{
    public string? Orchestrate(EditingRequest request, List<SourceChange> changes)
    {
        var failure = plan.Execute(request, changes);
        if (failure != null)
        {
            return request.Groups.Count > 1 ? $"{failure}{Environment.NewLine}No groups applied." : failure;
        }

        var invalid = check.Execute(request, changes);
        return invalid == null ? null : $"{invalid} No files written.";
    }
}
