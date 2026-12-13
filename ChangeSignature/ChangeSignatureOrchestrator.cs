using EditBear.FileEdits;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureOrchestrator
{
    public FileEditResult Orchestrate(ChangeSignatureRequest request, out SignaturePlan plan)
    {
        plan = new PlanSignatureChangeUseCase().Execute(request);
        if (plan.Error.Length > 0)
        {
            return new FileEditResult { Error = plan.Error };
        }

        return new ApplyFileEditsUseCase().Execute(plan.Files, request.Preview);
    }
}
