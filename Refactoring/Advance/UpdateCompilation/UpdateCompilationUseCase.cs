using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class UpdateCompilationUseCase : IUseCase<AdvanceRefactoringRequest, UpdateCompilationResult>
{
    public Result<UpdateCompilationResult> Execute(AdvanceRefactoringRequest request)
    {
        // Group replacements against the exact trees used to plan this step
        var project = request.Project;
        var step = request.Step;
        var edits = step.Edits
            .GroupBy(edit => edit.Tree)
            .ToDictionary(group => group.Key, OrderedChanges);
        var updated = new Dictionary<SyntaxTree, SyntaxTree>();
        var files = project.Files.ToDictionary(file => file.Path, SourcePaths.Comparer);
        var compilation = project.Compilation;

        // Translate whole-file edits using the current snapshot, including newly created files
        foreach (var pair in step.Replacements)
        {
            if (project.Tree(pair.Key) is not SyntaxTree tree || !files.TryGetValue(pair.Key, out var source))
                return new Result<UpdateCompilationResult>.Failure("An edit must stay within the current source scope.");

            if (source.Text == pair.Value)
                continue;

            var span = new TextSpan(0, source.Text.Length);
            var replacement = new TextChange(span, pair.Value);

            if (!edits.TryAdd(tree, [replacement]))
                return new Result<UpdateCompilationResult>.Failure($"Conflicting changes in {pair.Key}.");
        }

        // Keep the original file snapshots for the final write
        foreach (var tree in project.Compilation.SyntaxTrees)
        {
            if (!edits.TryGetValue(tree, out var changes))
            {
                updated.Add(tree, tree);

                continue;
            }

            if (!files.TryGetValue(tree.FilePath, out var original))
                return new Result<UpdateCompilationResult>.Failure("Unknown source path.");

            var text = tree.GetText();

            if (ConflictingChanges(changes, text.Length))
                return new Result<UpdateCompilationResult>.Failure($"Conflicting changes in {tree.FilePath}.");

            var replacement = text.WithChanges(changes);
            var next = tree.WithChangedText(replacement);
            updated.Add(tree, next);
            compilation = compilation.ReplaceSyntaxTree(tree, next);
            files[original.Path] = new SourceChange
            {
                Path = original.Path,
                Original = original.Original,
                EncodingSource = original.EncodingSource,
                Text = replacement.ToString()
            };
        }

        if (edits.Keys.Any(tree => !updated.ContainsKey(tree)))
            return new Result<UpdateCompilationResult>.Failure("An edit must stay within the current source scope.");

        // Make new types available to later steps before writing any files
        foreach (var file in step.Created)
        {
            if (!files.TryAdd(file.Path, file))
                return new Result<UpdateCompilationResult>.Failure($"Destination already exists: {file.Path}");

            var tree = CSharpSyntaxTree.ParseText(file.Text, path: file.Path);
            compilation = compilation.AddSyntaxTrees(tree);
        }

        // Give the new compilation its own semantic model cache
        var sources = project.Files
            .Select(source => files[source.Path])
            .Concat(step.Created);
        var ordered = OrderFiles(sources, step.PreferredOrder);
        var snapshot = new RefactoringProject
        {
            Compilation = compilation,
            Root = project.Root,
            VisualBasic = project.VisualBasic,
            Files = ordered
        };
        var result = new UpdateCompilationResult { Project = snapshot, Updated = updated, Edits = edits };

        return new Result<UpdateCompilationResult>.Success(result);
    }

    private List<TextChange> OrderedChanges(IGrouping<SyntaxTree, RefactoringEdit> edits) =>
        edits
            .Select(edit => edit.Change)
            .OrderBy(change => change.Span.Start)
            .ThenBy(change => change.Span.Length)
            .ToList();

    private bool ConflictingChanges(List<TextChange> changes, int length)
    {
        var end = 0;

        foreach (var change in changes)
        {
            if (change.Span.Start < end || change.Span.End > length)
                return true;

            end = change.Span.End;
        }

        return false;
    }

    private List<SourceChange> OrderFiles(IEnumerable<SourceChange> files, List<string> first)
    {
        if (first.Count == 0)
            return files.ToList();

        return files
            .OrderBy(file =>
            {
                var index = first.IndexOf(file.Path);

                return index < 0 ? first.Count : index;
            })
            .ToList();
    }
}
