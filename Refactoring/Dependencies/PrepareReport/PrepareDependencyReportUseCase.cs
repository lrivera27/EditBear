using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class PrepareDependencyReportUseCase
    : IUseCase<PrepareDependencyReportRequest, PrepareDependencyReportResult>
{
    private const int SourceLimit = 12000;

    public Result<PrepareDependencyReportResult> Execute(PrepareDependencyReportRequest request)
    {
        // Show planned source and original callers only for a context request
        var plan = request.Plan;
        var lines = SourcePreview(plan, request.Context.SourceRoot);
        lines.AddRange(request.Context.Examples);

        // Keep constructor and call counts between the source and test examples
        var signature = plan.Signature;
        lines.Add($"Planned constructors: {signature.Targets.Count}, call sites: {plan.Calls}");

        // Distinguish newly created classes from existing dependencies
        var summary = Summary(signature, plan.Calls);
        var report = new PrepareDependencyReportResult
        {
            Edits = plan.Edits,
            Dependency = signature.Created,
            Messages = lines,
            Summary = summary
        };

        return new Result<PrepareDependencyReportResult>.Success(report);
    }

    private List<string> SourcePreview(PlanDependencyResult plan, string? root)
    {
        if (root == null)
            return [];

        var lines = new List<string> { $"Use the shared parameter '{plan.Signature.Name}'. Factory blocks: {plan.FactoryBlocks}" };

        var updated = PreviewTrees(plan);
        var sources = Sources(plan, root, updated);
        lines.AddRange(sources);

        var factories = Factories(plan, root, updated);
        lines.AddRange(factories);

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

    private string Summary(ResolveDependencyResult signature, int count)
    {
        var name = signature.Type
            .Split('.')
            .Last()
            .Replace("global::", "");
        var calls = count == 1 ? "1 call" : $"{count} calls";

        if (signature.Created == null && signature.Targets.Count == 1)
            return $"added {name} to {signature.Targets.Keys.First().Name} and updated {calls}";

        var action = signature.Created == null ? "wired" : "created and wired";

        return $"{action} {name} into {calls}";
    }
}
