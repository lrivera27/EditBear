using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DependencyContextFormatter(DependencyExamples examples)
{
    private const int SourceLimit = 12000;

    public List<string> Format(PlanDependencyResult plan, RefactoringProject project)
    {
        var lines = new List<string> { $"Use the shared parameter '{plan.Signature.Name}'. Factory blocks: {plan.FactoryBlocks}" };

        var updated = PreviewTrees(plan);
        var sources = Sources(plan, project.Root, updated);
        lines.AddRange(sources);

        var factories = Factories(plan, project.Root, updated);
        lines.AddRange(factories);

        var related = examples.Find(project, plan.Signature.Targets.Keys);
        lines.AddRange(related);

        return lines;
    }

    private Dictionary<SyntaxTree, SyntaxTree> PreviewTrees(PlanDependencyResult plan)
    {
        var targets = plan.Signature.Targets.Values.Select(node => node.SyntaxTree);
        var factories = plan.Factories.Select(factory => factory.Tree);
        var visible = targets
            .Concat(factories)
            .ToHashSet();
        var edits = plan.Edits.ToLookup(edit => edit.Tree, edit => edit.Change);
        var updated = new Dictionary<SyntaxTree, SyntaxTree>();

        foreach (var tree in visible)
        {
            var changes = edits[tree]
                .OrderBy(edit => edit.Span.Start)
                .ThenBy(edit => edit.Span.Length);
            var text = tree
                .GetText()
                .WithChanges(changes);
            var preview = tree.WithChangedText(text);
            updated.Add(tree, preview);
        }

        return updated;
    }

    private IEnumerable<string> Sources(
        PlanDependencyResult plan,
        string root,
        Dictionary<SyntaxTree, SyntaxTree> updated)
    {
        var remaining = SourceLimit;
        var signature = plan.Signature;
        var files = signature.Targets.Values
            .Select(node => node.SyntaxTree)
            .Distinct();

        foreach (var file in files)
        {
            var path = Path.GetRelativePath(root, file.FilePath);
            var source = updated[file].ToString();

            if (source.Length > remaining)
            {
                yield return $"Source omitted for {path}";

                continue;
            }

            remaining -= source.Length;

            yield return path + Environment.NewLine + source;
        }

        if (signature.Created is not { } created)
            yield break;

        var destination = Path.GetRelativePath(root, created.Path);

        yield return created.Text.Length > remaining
            ? $"Source omitted for {destination}"
            : destination + Environment.NewLine + created.Text;
    }

    private IEnumerable<string> Factories(
        PlanDependencyResult plan,
        string root,
        Dictionary<SyntaxTree, SyntaxTree> updated)
    {
        foreach (var factory in plan.Factories)
        {
            var tree = updated[factory.Tree];
            var start = factory.Start;
            var current = tree
                .GetRoot()
                .FindToken(start).Parent?.FirstAncestorOrSelf<StatementSyntax>();
            var line = tree.GetText().Lines.GetLineFromPosition(start).LineNumber + 1;
            var path = Path.GetRelativePath(root, tree.FilePath);

            yield return $"{path}:{line}  {current}";
        }
    }
}
