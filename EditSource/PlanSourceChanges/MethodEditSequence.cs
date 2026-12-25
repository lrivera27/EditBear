using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class MethodEditSequence(List<EditSourceRequest> requests)
{
    private readonly MethodSelection _methods = new(isVisualBasic: false);
    private readonly List<int> _pending = Enumerable.Range(0, requests.Count).ToList();
    private readonly int[] _next = new int[requests.Count];
    private string _firstError = string.Empty;

    public string? VerificationError { get; private set; }

    public string? Plan(RefactorProject project)
    {
        // Keep the starting compilation intact for a retry if we cannot prove the steps independent
        var staged = new RefactorProject(project.Snapshot.Compilation, project.Root, project.Incomplete, project.VisualBasicFiles);
        while (_pending.Count > 0)
        {
            // Finish each leading group of body edits before resolving the next set of local names
            var replacements = _pending.Where(NeedsText).ToList();
            var indices = replacements.Count == 0 ? _pending : replacements;
            var sources = indices.Select(index => staged.Find(requests[index].SourcePath)).OfType<SyntaxTree>().ToList();
            if (sources.Count != indices.Count)
            {
                return null;
            }

            var advanced = replacements.Count == 0
                ? PlanRenames(staged, sources)
                : PlanText(staged, sources, replacements);
            if (!advanced)
            {
                return null;
            }

            _pending.RemoveAll(index => _next[index] == requests[index].Changes.Count);
        }

        if (_firstError.Length > 0)
        {
            return _firstError;
        }

        return project.TryAcceptEdits(staged) ? string.Empty : null;
    }

    private bool NeedsText(int index)
    {
        return !requests[index].Changes[_next[index]].RequiresCSharpModel;
    }

    private bool PlanText(RefactorProject project, List<SyntaxTree> sources, List<int> indices)
    {
        var edits = sources.Select(tree => new EditedTree(tree)).ToList();
        var errors = new string[edits.Count];
        var ends = new int[edits.Count];
        var failures = SourceFiles.AnalyzeInParallel(edits.Count, position =>
        {
            var index = indices[position];
            var request = requests[index];
            var start = _next[index];
            var end = SourceTextEdits.EndOfTextChanges(request.Changes, start);
            ends[position] = end;
            errors[position] = SourceTextEdits.PlanText(edits[position], request, start, end);
        });

        for (var position = 0; position < edits.Count; position++)
        {
            if (failures[position] != null)
            {
                return false;
            }

            var index = indices[position];
            if (errors[position].Length > 0)
            {
                KeepEarlier(index, $"'{requests[index].SourcePath}': {errors[position]}");
                return true;
            }

            var edit = edits[position];
            if (!edit.Original.IsEquivalentTo(edit.Updated, topLevel: true))
            {
                return false;
            }
        }

        var error = project.ApplyTrees(edits);
        if (error.Length > 0)
        {
            VerificationError = error;
            return false;
        }

        for (var position = 0; position < indices.Count; position++)
        {
            _next[indices[position]] = ends[position];
        }

        return true;
    }

    private bool PlanRenames(RefactorProject project, List<SyntaxTree> sources)
    {
        var files = new List<LocalRename>(_pending.Count);
        for (var position = 0; position < _pending.Count; position++)
        {
            var index = _pending[position];
            var changes = requests[index].Changes;
            var start = _next[index];
            var end = _methods.EndOfGroup(changes, start, changes.Count);
            var group = changes[start..end];
            var file = new LocalRename(sources[position], group, start);
            files.Add(file);
        }

        var error = LocalRename.Plan(project, files);
        if (error.Length == 0)
        {
            for (var position = 0; position < files.Count; position++)
            {
                _next[_pending[position]] = files[position].NextChangeIndex;
            }

            return true;
        }

        var failed = files.FindIndex(file => file.CollectionError.Length > 0);
        if (failed < 0)
        {
            // Collection succeeded. The combined edit failed verification without a file index
            VerificationError = error;
            return false;
        }

        KeepEarlier(_pending[failed], error);
        return true;
    }

    private void KeepEarlier(int index, string error)
    {
        // This step has not changed the project. Only earlier files could fail first in a later step
        _firstError = error;
        _pending.RemoveAll(item => item >= index);
    }
}
