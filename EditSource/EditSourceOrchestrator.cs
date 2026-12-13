using EditBear.FileEdits;
using EditBear.Refactor;

namespace EditBear.EditSource;

internal class EditSourceOrchestrator
{
    public EditSourceResult Orchestrate(
        IReadOnlyList<EditSourceGroup> groups,
        bool preview,
        bool check,
        List<string> references)
    {
        var targets = new ResolveEditTargetsUseCase().Execute(groups);
        if (targets.Error.Length > 0)
        {
            return EditSourceResult.Failure(targets.Error);
        }

        var requests = targets.Requests;
        var csharp = requests.Where(IsCSharp).ToList();
        var requireCheck = check || references.Count > 0;
        if (requireCheck && csharp.Count == 0)
        {
            return EditSourceResult.Failure("--check needs at least one C# source.");
        }

        FileEditResult files;
        if (NeedsProject(csharp, requireCheck))
        {
            files = ApplyProjectEdits(requests, csharp, references, preview);
        }
        else
        {
            var planner = new PlanSourceChangesUseCase();
            files = new ApplyFileEditsUseCase().Execute(requests, preview, planner.Execute);
        }

        return new EditSourceResult { Requests = requests, Files = files };
    }

    private static bool IsCSharp(EditSourceRequest request)
    {
        return request.SourcePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
    }

    private static bool NeedsProject(List<EditSourceRequest> csharp, bool requireCheck)
    {
        return csharp.Count > 0 && (requireCheck
            || csharp.Any(item => item.Changes.Any(change => change.RequiresCSharpModel))
            || Directory.EnumerateFiles(".", "*.csproj").Any());
    }

    private static FileEditResult ApplyProjectEdits(
        List<EditSourceRequest> requests,
        List<EditSourceRequest> csharp,
        List<string> references,
        bool preview)
    {
        var load = RefactorProject.Load(".", references);
        if (load.Project is not { } project)
        {
            return new FileEditResult { Error = load.Error };
        }

        var planner = new PlanSourceChangesUseCase();
        var error = planner.Execute(project, csharp);
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        error = project.Validate();
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        // Restore the original order across checked C# plans and independent VB edits
        var plans = project.Plans().ToDictionary(item => item.SourcePath, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<PlannedSourceEdit>();
        foreach (var request in requests)
        {
            if (!IsCSharp(request))
            {
                var independentEdit = planner.Execute(request);
                ordered.Add(independentEdit);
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
