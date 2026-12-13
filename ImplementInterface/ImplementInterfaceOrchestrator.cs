using EditBear.CreateClasses;
using EditBear.FileEdits;

namespace EditBear.ImplementInterface;

internal class ImplementInterfaceOrchestrator(
    PlanImplementationsUseCase planImplementations,
    PlanClassFilesUseCase planClassFiles,
    ApplyFileEditsUseCase applyEdits,
    VerifyImplementationsUseCase verifyImplementations)
{
    public ImplementationResult Orchestrate(ImplementInterfaceRequest request)
    {
        var result = new ImplementationResult();
        var plan = planImplementations.Execute(request);
        if (plan.Error.Length > 0)
        {
            result.Files.Error = plan.Error;
            return result;
        }

        if (request.Apply || request.Preview)
        {
            var files = PlanFiles(plan);
            result.Files = applyEdits.Execute(files, request.Preview);
        }

        if (request.Preview || !result.Files.Succeeded)
        {
            return result;
        }

        result.Files.Error = verifyImplementations.Execute(request, plan);
        if (result.Files.Succeeded)
        {
            result.RecordVerification(plan);
        }

        return result;
    }

    private IEnumerable<PlannedClassFiles> PlanFiles(ImplementationPlan plan)
    {
        foreach (var output in plan.Sources)
        {
            var directory = Path.GetDirectoryName(output.Key);
            if (directory == null)
            {
                yield return new PlannedClassFiles { Error = $"Choose an output directory for '{output.Key}'." };
                yield break;
            }

            var fileName = Path.GetFileName(output.Key);
            var source = new Dictionary<string, string> { [fileName] = output.Value };
            yield return planClassFiles.Execute(directory, source);
        }
    }
}
