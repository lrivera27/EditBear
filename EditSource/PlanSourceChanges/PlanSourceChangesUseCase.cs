using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class PlanSourceChangesUseCase(SourceEditPlanner planSourceEdit)
{
    public PlannedSourceEdit Execute(EditSourceRequest request)
    {
        return planSourceEdit.Plan(request.SourcePath, source =>
        {
            var result = PlanText(source, request, 0, request.Changes.Count);
            if (result.Error.Length == 0 && result.RemainingSource == source)
            {
                result.Error = "The requested changes leave the source unchanged.";
            }

            return result;
        });
    }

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
            plans[index] = PlanText(source, request, 0, request.Changes.Count);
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
            if (error.Length > 0)
            {
                if (change.RequiresCSharpModel)
                {
                    var operation = change.Operation == EditOperation.Rename ? "--rename" : "--extract-lines";
                    return $"'{request.SourcePath}': {change.ChangeLabel(index)} {operation} in '{change.Scope}'. {error}";
                }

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
        var result = PlanText(source, request, start, end);
        if (result.Error.Length > 0)
        {
            return $"'{request.SourcePath}': {result.Error}";
        }

        var changes = new SourceChanges();
        changes.Replace(tree, result.RemainingSource);
        return project.Change(changes);
    }

    private static SourceEditContent PlanText(string source, EditSourceRequest request, int start, int end)
    {
        var isVisualBasic = request.SourcePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var text = source;
        var newline = FileContent.GetLineBreak(source);
        var literals = new LiteralEdits(newline, isVisualBasic);
        var methods = new MethodBatch(isVisualBasic, literals);
        var index = start;
        while (index < end)
        {
            var change = request.Changes[index];
            var next = methods.EndOfGroup(request.Changes, index, end);
            var result = change.HasPattern || next > index + 1
                ? methods.Apply(text, request.Changes, index, next)
                : ApplySingle(text, change, index, literals, newline, isVisualBasic);
            if (result.Error.Length > 0)
            {
                return result;
            }

            text = result.RemainingSource;
            index = next;
        }

        return new SourceEditContent { RemainingSource = text };
    }

    private static SourceEditContent ApplySingle(
        string text,
        SourceChange change,
        int index,
        LiteralEdits literals,
        string newline,
        bool isVisualBasic)
    {
        var literal = change.Operation is EditOperation.Replace or EditOperation.ReplaceComment
            or EditOperation.Between or EditOperation.Before or EditOperation.After;
        var result = literal
            ? literals.Apply(text, change)
            : ApplyStructuralChange(text, change, newline, isVisualBasic);
        if (result.Error.Length > 0)
        {
            result.Error = $"{change.ChangeLabel(index)} {result.Error}";
        }

        return result;
    }

    private static SourceEditContent ApplyStructuralChange(string text, SourceChange change, string newline, bool isVisualBasic)
    {
        if (isVisualBasic)
        {
            return change.Operation switch
            {
                EditOperation.Body => VisualBasicSource.ReplaceBody(text, change.Find, change.Text, newline),
                EditOperation.AddMethod => VisualBasicSource.Add(text, change.Text, newline),
                EditOperation.Properties => VisualBasicSource.Properties(text, change.Properties, newline),
                EditOperation.AddDependency when change.DependencyPosition != null =>
                    new SourceEditContent { Error = "--position requires a C# constructor." },
                EditOperation.AddDependency => VisualBasicSource.AddDependency(text, change.Text, newline),
                EditOperation.Rename or EditOperation.Extract => VisualBasicRefactor.Execute(text, change, newline),
                _ => new SourceEditContent { Error = "Unknown edit operation." },
            };
        }

        return change.Operation switch
        {
            EditOperation.Body => CSharpMethod.ReplaceBody(text, change.Find, change.Text, newline),
            EditOperation.AddMethod => CSharpMembers.Add(text, change.Text, newline),
            EditOperation.Properties => CSharpMembers.Properties(text, change.Properties, newline),
            EditOperation.AddDependency => CSharpMembers.AddDependency(text, change.Text, newline, change.DependencyPosition),
            EditOperation.Extract => CSharpRefactor.Extract(text, change.Scope, change.Text, newline),
            _ => new SourceEditContent { Error = "Unknown edit operation." },
        };
    }
}
