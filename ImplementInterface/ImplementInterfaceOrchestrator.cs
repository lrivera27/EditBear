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
            var planner = new PlanClassFilesUseCase();
            var files = plan.Sources.Select(output => planner.Execute(
                Path.GetDirectoryName(output.Key)!,
                new Dictionary<string, string> { [Path.GetFileName(output.Key)] = output.Value }));

            result.Files = new ApplyFileEditsUseCase().Execute(files, request.Preview);
        }

        if (request.Preview || !result.Files.Succeeded)
        {
            return result;
        }

        result.Files.Error = new VerifyImplementationsUseCase().Execute(request, plan);
        if (result.Files.Succeeded)
        {
            result.VerifiedFiles = plan.Sources.Count;
            result.Properties = plan.PropertiesPerClass * result.VerifiedFiles;
            result.Assignments = plan.HasConstructor ? result.Properties : 0;
        }

        return result;
    }
}
