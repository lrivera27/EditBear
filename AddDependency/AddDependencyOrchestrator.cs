using EditBear.FileEdits;

namespace EditBear.AddDependency;

internal class AddDependencyOrchestrator
{
    public FileEditResult Orchestrate(AddDependencyRequest request, out int calls)
    {
        var plans = new PlanAddDependencyUseCase().Execute(request, out calls);
        return new ApplyFileEditsUseCase().Execute(plans, request.Preview);
    }
}
