using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;

namespace EditBear.EditSource;

internal class EditSourceOrchestrator(
    ResolveEditTargetsUseCase resolveTargets,
    LoadEditProjectUseCase loadProject,
    PlanSourceChangesUseCase planChanges,
    CheckEditProjectsUseCase checkProjects,
    PlanEditFilesUseCase planFiles,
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

        // Claim every target before opening any of them. The writer rechecks identities and destinations
        using var locks = new SourceEditLocks();
        var paths = requests.Select(request => request.SourcePath);
        var busy = locks.ProtectPlanning(paths);
        if (busy.Length > 0)
        {
            return EditSourceResult.Failure(busy);
        }

        var plans = new Dictionary<string, PlannedSourceEdit>(StringComparer.OrdinalIgnoreCase);
        var error = PlanProjects(csharp, requireCheck, references, plans, projectReferences);
        if (error.Length > 0)
        {
            return EditSourceResult.Failure(error);
        }

        var edits = planFiles.Execute(requests, plans, checkFormat);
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
        var sources = new SourceCompilation();
        try
        {
            var groups = csharp.GroupBy(request => roots.Resolve(request, requireCheck), StringComparer.OrdinalIgnoreCase).ToList();
            if (projectReferences && groups is not [{ Key: not null }])
            {
                return "Use --project-references with files from one C# project.";
            }

            var projects = new OrderedDictionary<RefactorProject, List<EditSourceRequest>>();
            foreach (var group in groups)
            {
                if (group.Key == null)
                {
                    continue;
                }

                var load = loadProject.Execute(group.Key, references, projectReferences, sources);
                if (load.Project is not { } project)
                {
                    return load.Error;
                }

                var requests = group.ToList();
                var error = planChanges.Execute(project, requests);
                if (error.Length > 0)
                {
                    return error;
                }

                projects.Add(project, requests);
            }

            return checkProjects.Execute(projects, plans, projectReferences);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not plan C# project edits. {error.Message}";
        }
    }
}
