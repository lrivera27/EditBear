using EditBear.CreateClasses;
using EditBear.FileEdits;

namespace EditBear.ImplementInterface;

internal class ImplementInterfaceOrchestrator
{
    public ImplementationResult Orchestrate(ImplementInterfaceRequest request)
    {
        var result = new ImplementationResult();
        var plan = new PlanImplementationsUseCase().Execute(request);
        if (plan.Error.Length > 0)
        {
            result.Files.Error = plan.Error;
            return result;
        }

        if (request.Apply || request.Preview)
        {
            var files = PlanFiles(plan);
            result.Files = new ApplyFileEditsUseCase().Execute(files, request.Preview);
        }

        if (request.Preview || !result.Files.Succeeded)
        {
            return result;
        }

        result.Files.Error = new VerifyImplementationsUseCase().Execute(request, plan);
        if (result.Files.Succeeded)
        {
            result.RecordVerification(plan);
        }

        return result;
    }

    private static IEnumerable<PlannedClassFiles> PlanFiles(ImplementationPlan plan)
    {
        var planner = new PlanClassFilesUseCase();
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
            yield return planner.Execute(directory, source);
        }
    }
}
