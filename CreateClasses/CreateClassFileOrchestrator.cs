using EditBear.FileEdits;

namespace EditBear.CreateClasses;

internal class CreateClassFileOrchestrator(
    CreateClassesUseCase createClasses,
    PlanClassFilesUseCase planClasses,
    ApplyFileEditsUseCase applyEdits)
{
    public FileEditResult Orchestrate(List<CreateClassFilesRequest> requests, bool preview)
    {
        var plans = new List<PlannedClassFiles>(requests.Count);
        foreach (var request in requests)
        {
            var generated = createClasses.Execute(request.Classes);
            if (!generated.Succeeded)
            {
                return new FileEditResult { Error = generated.Error };
            }

            var plan = planClasses.Execute(request, generated.Classes);
            if (plan.Error.Length > 0)
            {
                return new FileEditResult { Error = plan.Error };
            }

            plans.Add(plan);
        }

        return applyEdits.Execute(plans, preview);
    }
}
