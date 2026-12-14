using EditBear.FileEdits;
using EditBear.Refactor;

namespace EditBear.EditSource;

internal class EditSourceOrchestrator(
    ResolveEditTargetsUseCase resolveTargets,
    PlanSourceChangesUseCase planChanges,
    ApplyFileEditsUseCase applyEdits)
{
    public EditSourceResult Orchestrate(
        IReadOnlyList<EditSourceGroup> groups,
        bool preview,
        bool check,
        List<string> references)
    {
        var targets = resolveTargets.Execute(groups);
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

        var plans = new Dictionary<string, PlannedSourceEdit>(StringComparer.OrdinalIgnoreCase);
        var error = PlanProjects(csharp, requireCheck, references, plans);
        if (error.Length > 0)
        {
            return EditSourceResult.Failure(error);
        }

        // Validate independent VB and loose-file edits alongside all projects in the original request order
        var files = applyEdits.Execute(requests, preview, request =>
        {
            return plans.TryGetValue(request.SourcePath, out var plan) ? plan : planChanges.Execute(request);
        });

        return new EditSourceResult { Requests = requests, Files = files };
    }

    private static bool IsCSharp(EditSourceRequest request)
    {
        return request.SourcePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
    }

    private string PlanProjects(
        List<EditSourceRequest> csharp,
        bool requireCheck,
        List<string> references,
        Dictionary<string, PlannedSourceEdit> plans)
    {
        var roots = new EditProjectRoots();
        try
        {
            var groups = csharp.GroupBy(request => roots.Resolve(request, requireCheck), StringComparer.OrdinalIgnoreCase);
            foreach (var group in groups)
            {
                if (group.Key == null)
                {
                    continue;
                }

                var requests = group.ToList();
                var error = PlanProject(group.Key, requests, references, plans);
                if (error.Length > 0)
                {
                    return error;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not plan C# project edits. {error.Message}";
        }

        return string.Empty;
    }

    private string PlanProject(
        string root,
        List<EditSourceRequest> requests,
        List<string> references,
        Dictionary<string, PlannedSourceEdit> plans)
    {
        var load = RefactorProject.Load(root, references, SourceScope.Project);
        if (load.Project is not { } project)
        {
            return load.Error;
        }

        var error = planChanges.Execute(project, requests);
        if (error.Length > 0)
        {
            return error;
        }

        error = project.Validate();
        if (error.Length > 0)
        {
            return error;
        }

        foreach (var plan in project.Plans())
        {
            if (plan.Error.Length > 0)
            {
                return plan.Error;
            }

            plans.Add(plan.SourcePath, plan);
        }

        foreach (var request in requests)
        {
            if (!plans.ContainsKey(request.SourcePath))
            {
                return $"The changes leave '{request.SourcePath}' unchanged.";
            }
        }

        return string.Empty;
    }
}
