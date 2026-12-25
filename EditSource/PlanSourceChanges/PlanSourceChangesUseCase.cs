using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class PlanSourceChangesUseCase
{
    public string Execute(RefactorProject project, List<EditSourceRequest> requests)
    {
        if (requests.Count < 2)
        {
            return PlanInOrder(project, requests);
        }

        // A text edit can change the meaning of a later rename. Only combine consecutive files
        var methods = new MethodSelection(isVisualBasic: false);
        var kinds = requests.Select(request => BatchKind(request, methods)).ToList();
        var start = 0;
        while (start < requests.Count)
        {
            var end = EndOfBatch(kinds, start);
            var files = start == 0 && end == requests.Count ? requests : requests[start..end];
            var error = PlanIndependentFiles(project, files, kinds[start]) ?? PlanInOrder(project, files);
            if (error.Length > 0)
            {
                return error;
            }

            start = end;
        }

        return string.Empty;
    }

    private static SourceBatchKind BatchKind(EditSourceRequest request, MethodSelection methods)
    {
        var changes = request.Changes;
        if (changes.All(change => !change.RequiresCSharpModel))
        {
            return SourceBatchKind.Text;
        }

        // Only combine local renames with edits confined to method bodies
        if (changes.All(IsMethodStep))
        {
            return methods.EndOfGroup(changes, 0, changes.Count) == changes.Count
                ? SourceBatchKind.LocalRenames
                : SourceBatchKind.MethodSequences;
        }

        return SourceBatchKind.Ordered;
    }

    private static bool IsMethodStep(SourceChange change)
    {
        return change.Operation == EditOperation.Rename
            || change.Selector != null && change.IsLiteral && change.Operation != EditOperation.ReplaceComment;
    }

    private static int EndOfBatch(List<SourceBatchKind> kinds, int start)
    {
        var end = start + 1;
        while (end < kinds.Count && kinds[end] == kinds[start])
        {
            end++;
        }

        return end;
    }

    private static string PlanInOrder(RefactorProject project, List<EditSourceRequest> requests)
    {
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

    private static string? PlanIndependentFiles(
        RefactorProject project,
        List<EditSourceRequest> requests,
        SourceBatchKind kind)
    {
        if (kind == SourceBatchKind.Ordered || requests.Count < 2)
        {
            return null;
        }

        // Two paths can resolve to the same tree. Such edits must see the previous version
        var trees = requests.Select(request => project.Find(request.SourcePath)).OfType<SyntaxTree>().ToList();
        if (trees.Distinct().Count() != requests.Count)
        {
            return null;
        }

        if (kind == SourceBatchKind.LocalRenames)
        {
            return PlanIndependentRenames(project, requests, trees);
        }

        if (kind == SourceBatchKind.MethodSequences)
        {
            return PlanMethodSequence(project, requests);
        }

        var edits = trees.Select(tree => new EditedTree(tree)).ToList();
        var errors = new string[requests.Count];
        var failures = SourceFiles.AnalyzeInParallel(requests.Count, index =>
        {
            var request = requests[index];
            errors[index] = SourceTextEdits.PlanText(edits[index], request, 0, request.Changes.Count);
        });

        // An earlier file may have a syntax error before a later one fails to match
        if (failures.Any(failure => failure != null) || errors.Any(error => error.Length > 0))
        {
            return null;
        }

        return project.ApplyTrees(edits);
    }

    private static string? PlanMethodSequence(RefactorProject project, List<EditSourceRequest> requests)
    {
        var sequence = new MethodEditSequence(requests);
        var result = sequence.Plan(project);
        if (sequence.VerificationError == null)
        {
            return result;
        }

        // A combined syntax or binding refusal must stand even if the ordered diagnostic is empty
        var diagnostic = PlanInOrder(project, requests);
        return diagnostic.Length > 0 ? diagnostic : sequence.VerificationError;
    }

    private static string PlanIndependentRenames(
        RefactorProject project,
        List<EditSourceRequest> requests,
        List<SyntaxTree> trees)
    {
        var files = new List<LocalRename>();
        for (var index = 0; index < requests.Count; index++)
        {
            var file = new LocalRename(trees[index], requests[index].Changes);
            files.Add(file);
        }

        return LocalRename.Plan(project, files);
    }

    private static string PlanFile(RefactorProject project, EditSourceRequest request)
    {
        var methods = new MethodSelection(isVisualBasic: false);
        var index = 0;
        while (index < request.Changes.Count)
        {
            var tree = project.Find(request.SourcePath);
            if (tree == null)
            {
                return $"Choose a C# source in the refactoring root. Review '{request.SourcePath}'.";
            }

            var change = request.Changes[index];
            var end = change.RequiresCSharpModel
                ? methods.EndOfGroup(request.Changes, index, request.Changes.Count)
                : SourceTextEdits.EndOfTextChanges(request.Changes, index);
            var error = change.Operation switch
            {
                EditOperation.Rename => PlanRenames(project, tree, request.Changes, index, end),
                EditOperation.ExtractLines => BlockExtraction.Plan(project, tree, change),
                _ => ApplyTextChanges(project, tree, request, index, end),
            };
            if (error.Length > 0 && change.Operation == EditOperation.ExtractLines)
            {
                return $"'{request.SourcePath}': {change.ChangeLabel(index)} --extract-lines in '{change.Scope}'. {error}";
            }

            if (error.Length > 0)
            {
                return error;
            }

            index = end;
        }

        return string.Empty;
    }

    private static string PlanRenames(
        RefactorProject project,
        SyntaxTree tree,
        List<SourceChange> changes,
        int start,
        int end)
    {
        var group = changes[start..end];
        var file = new LocalRename(tree, group, start);
        return LocalRename.Plan(project, [file]);
    }

    private static string ApplyTextChanges(
        RefactorProject project,
        SyntaxTree tree,
        EditSourceRequest request,
        int start,
        int end)
    {
        var edit = new EditedTree(tree);
        var error = SourceTextEdits.PlanText(edit, request, start, end);
        if (error.Length > 0)
        {
            return $"'{request.SourcePath}': {error}";
        }

        return project.ApplyTrees([edit]);
    }
}
