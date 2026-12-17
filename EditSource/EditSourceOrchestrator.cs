using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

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
        List<string> references,
        bool projectReferences,
        bool checkFormat)
    {
        var targets = resolveTargets.Execute(groups);
        if (targets.Error.Length > 0)
        {
            return EditSourceResult.Failure(targets.Error);
        }

        var requests = targets.Requests;
        var csharp = requests.Where(IsCSharp).ToList();
        if (projectReferences && (references.Count > 0 || csharp.Count != requests.Count))
        {
            return EditSourceResult.Failure("Use --project-references with only C# files and no --reference.");
        }

        var requireCheck = check || references.Count > 0;
        if (requireCheck && csharp.Count == 0)
        {
            return EditSourceResult.Failure("--check needs at least one C# source.");
        }

        var plans = new Dictionary<string, PlannedSourceEdit>(StringComparer.OrdinalIgnoreCase);
        var error = PlanProjects(csharp, requireCheck, references, plans, projectReferences);
        if (error.Length > 0)
        {
            return EditSourceResult.Failure(error);
        }

        // Validate independent VB and loose-file edits alongside all projects in the original request order
        var edits = SourceEditBatch.Plan(requests, request =>
        {
            var edit = plans.TryGetValue(request.SourcePath, out var plan) ? plan : planChanges.Execute(request);
            if (checkFormat && edit.Error.Length == 0)
            {
                edit.Error = ChangedFormatting.Check(edit);
            }

            return edit;
        });

        var files = applyEdits.Execute(edits, preview);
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
        Dictionary<string, PlannedSourceEdit> plans,
        bool projectReferences)
    {
        var roots = new EditProjectRoots();
        try
        {
            if (projectReferences)
            {
                var projects = csharp.Select(request => roots.Resolve(request, requireCheck)).Distinct().Take(2).ToList();
                if (projects is not [string root])
                {
                    return "Use --project-references with files from one C# project.";
                }

                var snapshot = new EditProjectReferences();
                var error = snapshot.Load(root, references);
                if (error.Length > 0)
                {
                    return error;
                }

                return PlanProject(root, csharp, references, plans, snapshot);
            }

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
        Dictionary<string, PlannedSourceEdit> plans,
        EditProjectReferences? snapshot = null)
    {
        var replaceFramework = snapshot?.IncludesFramework == true;
        var load = RefactorProject.Load(root, references, SourceScope.Project, replaceFramework);
        if (load.Project is not { } project)
        {
            return load.Error;
        }

        var error = planChanges.Execute(project, requests);
        if (error.Length > 0)
        {
            return error;
        }

        if (snapshot != null && project.Incomplete.Length == 0)
        {
            var failure = project.Snapshot.Compilation.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
            if (failure != null)
            {
                return $"Cannot verify the edited C# project. {failure} No files written.";
            }
        }
        else
        {
            error = project.Validate();
            if (error.Length > 0)
            {
                return error;
            }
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
