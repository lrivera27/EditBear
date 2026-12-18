using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class PlanSourceChangesUseCase
{
    public string Execute(RefactorProject project, List<EditSourceRequest> requests)
    {
        var combined = PlanIndependentFiles(project, requests);
        if (combined != null)
        {
            return combined;
        }

        foreach (var request in requests)
        {
            var error = PlanFile(project, request);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    private static string? PlanIndependentFiles(RefactorProject project, List<EditSourceRequest> requests)
    {
        if (requests.Count < 2 || requests.Any(request => request.Changes.Any(change => change.RequiresCSharpModel)))
        {
            return null;
        }

        // Two paths can resolve to the same tree. Such edits must see the previous version
        var trees = requests.Select(request => project.Find(request.SourcePath)).OfType<SyntaxTree>().ToList();
        if (trees.Distinct().Count() != requests.Count)
        {
            return null;
        }

        var plans = new SourceEditContent[requests.Count];
        var failures = SourceFiles.AnalyzeInParallel(requests.Count, index =>
        {
            var source = trees[index].GetText().ToString();
            var request = requests[index];
            plans[index] = SourceTextEdits.PlanText(source, request, 0, request.Changes.Count);
        });

        // An earlier file may have a syntax error before a later one fails to match
        if (failures.Any(failure => failure != null) || plans.Any(plan => plan.Error.Length > 0))
        {
            return null;
        }

        var changes = new SourceChanges();
        for (var index = 0; index < requests.Count; index++)
        {
            changes.Replace(trees[index], plans[index].RemainingSource);
        }

        return project.Change(changes);
    }

    private static string PlanFile(RefactorProject project, EditSourceRequest request)
    {
        var index = 0;
        while (index < request.Changes.Count)
        {
            var tree = project.Find(request.SourcePath);
            if (tree == null)
            {
                return $"Choose a C# source in the refactoring root. Review '{request.SourcePath}'.";
            }

            var change = request.Changes[index];
            var end = change.RequiresCSharpModel ? index + 1 : EndOfTextChanges(request.Changes, index);
            var error = change.Operation switch
            {
                EditOperation.Rename => LocalRename.Plan(project, tree, change),
                EditOperation.ExtractLines => BlockExtraction.Plan(project, tree, change),
                _ => ApplyTextChanges(project, tree, request, index, end),
            };
            if (error.Length > 0 && change.RequiresCSharpModel)
            {
                var operation = change.Operation == EditOperation.Rename ? "--rename" : "--extract-lines";
                return $"'{request.SourcePath}': {change.ChangeLabel(index)} {operation} in '{change.Scope}'. {error}";
            }

            if (error.Length > 0)
            {
                return error;
            }

            index = end;
        }

        return string.Empty;
    }

    private static int EndOfTextChanges(List<SourceChange> changes, int start)
    {
        // Adjacent text edits can leave incomplete syntax between replacements
        var next = changes.FindIndex(start, item => item.RequiresCSharpModel);
        return next < 0 ? changes.Count : next;
    }

    private static string ApplyTextChanges(
        RefactorProject project,
        SyntaxTree tree,
        EditSourceRequest request,
        int start,
        int end)
    {
        var source = tree.GetText().ToString();
        var result = SourceTextEdits.PlanText(source, request, start, end);
        if (result.Error.Length > 0)
        {
            return $"'{request.SourcePath}': {result.Error}";
        }

        var changes = new SourceChanges();
        changes.Replace(tree, result.RemainingSource);
        return project.Change(changes);
    }
}
