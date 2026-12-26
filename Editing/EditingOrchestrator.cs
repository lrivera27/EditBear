using EditBear.Writing;

namespace EditBear.Editing;

public class EditingOrchestrator(PlanEditingUseCase plan, CheckEditingUseCase check)
{
    public Result<List<SourceChange>> Orchestrate(EditingRequest request)
    {
        var planned = plan.Execute(request, []);

        if (planned is Result<List<SourceChange>>.Failure failure)
        {
            var message = request.Groups.Count > 1 ? $"{failure.Error}{Environment.NewLine}No groups applied." : failure.Error;

            return new Result<List<SourceChange>>.Failure(message);
        }

        var changes = ((Result<List<SourceChange>>.Success)planned).Value;
        var checkedPlan = check.Execute(request, changes);

        if (checkedPlan is Result<List<SourceChange>>.Failure invalid)
        {
            return new Result<List<SourceChange>>.Failure($"{invalid.Error} No files written.");
        }

        return checkedPlan;
    }
}
