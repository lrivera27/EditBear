using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class CheckEditProjectsUseCase
{
    public string Execute(
        OrderedDictionary<RefactorProject, List<EditSourceRequest>> projects,
        Dictionary<string, PlannedSourceEdit> plans,
        bool requireClean)
    {
        var edited = EditedSources(projects);
        var updates = new Dictionary<Compilation, Compilation>(ReferenceEqualityComparer.Instance);
        foreach (var pair in projects)
        {
            var project = pair.Key;
            if (project.Incomplete.Length == 0 && pair.Value.Any(request =>
                project.Find(request.SourcePath) is { } tree && ConditionalEditCheck.HasConditions(tree)))
            {
                return "Review conditional compilation. An edit introduced #if directives. No files written.";
            }

            var error = project.Incomplete.Length > 0 && !requireClean
                ? ConditionalEditCheck.Validate(project, pair.Value)
                : Validate(project, edited, updates, requireClean);
            if (error.Length > 0)
            {
                return error;
            }

            error = CollectPlans(project, pair.Value, plans);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    private static Dictionary<string, SyntaxTree> EditedSources(OrderedDictionary<RefactorProject, List<EditSourceRequest>> projects)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var sources = new Dictionary<string, SyntaxTree>(comparer);
        if (projects.Count < 2)
        {
            return sources;
        }

        foreach (var pair in projects)
        {
            foreach (var request in pair.Value)
            {
                if (pair.Key.Find(request.SourcePath) is { } tree)
                {
                    sources.Add(tree.FilePath, tree);
                }
            }
        }

        return sources;
    }

    private static string Validate(
        RefactorProject project,
        Dictionary<string, SyntaxTree> edited,
        Dictionary<Compilation, Compilation> updates,
        bool requireClean)
    {
        var compilation = project.Snapshot.Compilation;
        if (edited.Count == 0)
        {
            return project.Validate(compilation, requireClean);
        }

        // Rebind direct project references only after all groups have planned their edits
        foreach (var reference in compilation.References.OfType<CompilationReference>())
        {
            if (updates.TryGetValue(reference.Compilation, out var validated))
            {
                var shared = validated.ToMetadataReference();
                compilation = compilation.ReplaceReference(reference, shared);
                continue;
            }

            var sibling = UpdatedSource(reference.Compilation, edited);
            if (sibling == reference.Compilation)
            {
                continue;
            }

            // A reference exposes declarations. Also check its changed bodies against its own framework
            var failure = sibling.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
            if (failure != null)
            {
                return $"New C# compiler error. {failure} No files written.";
            }

            updates.Add(reference.Compilation, sibling);
            var updated = sibling.ToMetadataReference();
            compilation = compilation.ReplaceReference(reference, updated);
        }

        return project.Validate(compilation, requireClean);
    }

    private static Compilation UpdatedSource(Compilation original, Dictionary<string, SyntaxTree> edited)
    {
        var updated = original;
        foreach (var tree in original.SyntaxTrees)
        {
            if (!edited.TryGetValue(tree.FilePath, out var replacement))
            {
                continue;
            }

            var text = replacement.GetText();
            var next = tree.WithChangedText(text);
            updated = updated.ReplaceSyntaxTree(tree, next);
        }

        return updated;
    }

    private static string CollectPlans(
        RefactorProject project,
        List<EditSourceRequest> requests,
        Dictionary<string, PlannedSourceEdit> plans)
    {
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
