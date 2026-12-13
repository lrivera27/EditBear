using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropagateOrchestrator
{
    public FileEditResult Orchestrate(PropagateRequest request)
    {
        var plans = new PlanPropagationUseCase().Execute(request);
        return new ApplyFileEditsUseCase().Execute(plans, request.Preview);
    }
}
