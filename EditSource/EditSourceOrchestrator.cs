using EditBear.FileEdits;
using EditBear.Refactor;

namespace EditBear.EditSource;

internal class EditSourceOrchestrator
{
    public FileEditResult Orchestrate(
        IReadOnlyList<EditSourceGroup> groups,
        bool preview,
        bool check,
        List<string> references,
        out List<EditSourceRequest> requests)
    {
        requests = new ResolveEditTargetsUseCase().Execute(groups, out var error);
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        var planner = new PlanSourceChangesUseCase();
        var csharp = requests.Where(item => item.SourcePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).ToList();
        if ((check || references.Count > 0) && csharp.Count == 0)
        {
            return new FileEditResult { Error = "--check needs at least one C# source." };
        }

        var semantic = csharp.Any(item => item.Changes.Any(change => change.Operation is EditOperation.Rename or EditOperation.ExtractLines));
        if (csharp.Count == 0 || !check && references.Count == 0 && !semantic && !Directory.EnumerateFiles(".", "*.csproj").Any())
        {
            return new ApplyFileEditsUseCase().Execute(requests, preview, planner.Execute);
        }

        var project = RefactorProject.Load(".", references, out error);
        if (project == null)
        {
            return new FileEditResult { Error = error };
        }

        error = planner.Execute(project, csharp);
        if (error.Length == 0)
        {
            error = project.Validate();
        }

        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        var plans = project.Plans().ToDictionary(item => item.SourcePath, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<PlannedSourceEdit>();
        foreach (var request in requests)
        {
            if (!request.SourcePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                ordered.Add(planner.Execute(request));
                continue;
            }

            if (!plans.TryGetValue(request.SourcePath, out var plan))
            {
                return new FileEditResult { Error = $"The changes leave '{request.SourcePath}' unchanged." };
            }

            ordered.Add(plan);
        }

        return new ApplyFileEditsUseCase().Execute(ordered, preview);
    }
}
