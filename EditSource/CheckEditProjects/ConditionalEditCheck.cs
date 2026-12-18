using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal static class ConditionalEditCheck
{
    // Bound the work even when every combination activates a different set of callers
    private const int MaximumSymbols = 4;

    public static string Validate(RefactorProject project, List<EditSourceRequest> requests)
    {
        var changes = requests.SelectMany(request => request.Changes);
        var updated = project.Snapshot.Compilation;
        if (changes.Any(change => change.RequiresCSharpModel || change.DependencyPosition != null)
            || updated.References.OfType<CompilationReference>().Any())
        {
            return project.Incomplete;
        }

        // A plan resolved against one branch cannot be reused to select targets in another
        var trees = project.Original.SyntaxTrees.Where(HasConditions).ToList();
        if (trees.Count == 0 || trees.Any(tree => !updated.ContainsSyntaxTree(tree))
            || updated.SyntaxTrees.Any(tree => !project.Original.ContainsSyntaxTree(tree) && HasConditions(tree)))
        {
            return project.Incomplete + " No files written. A target contains conditional code.";
        }

        var names = trees.SelectMany(Symbols).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (names.Count > MaximumSymbols)
        {
            return project.Incomplete + $" No files written. An edit can check up to {MaximumSymbols} conditional symbols.";
        }

        var error = CompilerCheck.NewErrors(project.Original, updated);
        if (error.Length > 0)
        {
            return error;
        }

        // The ordinary compilation already checked the empty symbol set
        var configurations = 1 << names.Count;
        for (var mask = 1; mask < configurations; mask++)
        {
            var enabled = names.Where((name, index) => (mask & (1 << index)) != 0).ToList();
            error = CheckConfiguration(project, trees, enabled);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    private static bool HasConditions(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        return root.ContainsDirectives && root.DescendantTrivia().Any(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia));
    }

    private static IEnumerable<string> Symbols(SyntaxTree tree)
    {
        return tree.GetRoot().DescendantTrivia()
            .Where(item => item.IsKind(SyntaxKind.IfDirectiveTrivia) || item.IsKind(SyntaxKind.ElifDirectiveTrivia))
            .Select(item => item.GetStructure()).OfType<ConditionalDirectiveTriviaSyntax>()
            .SelectMany(item => item.Condition.DescendantNodesAndSelf()).OfType<IdentifierNameSyntax>()
            .Select(identifier => identifier.Identifier.ValueText);
    }

    private static string CheckConfiguration(
        RefactorProject project,
        List<SyntaxTree> trees,
        List<string> enabled)
    {
        var before = project.Original;
        var after = project.Snapshot.Compilation;
        foreach (var tree in trees)
        {
            var options = (CSharpParseOptions)tree.Options;
            var configured = options.WithPreprocessorSymbols(enabled);
            var text = tree.GetText();
            var active = CSharpSyntaxTree.ParseText(text, configured, tree.FilePath);
            if (active.GetDiagnostics().Any(item => item.Severity == DiagnosticSeverity.Error))
            {
                return $"Review conditional compilation in '{tree.FilePath}'. An alternate branch has syntax errors. No files written.";
            }

            before = before.ReplaceSyntaxTree(tree, active);
            after = after.ReplaceSyntaxTree(tree, active);
        }

        var error = CompilerCheck.NewErrors(before, after);
        return error.Length == 0 ? string.Empty : $"Compiler check failed with {string.Join(", ", enabled)} defined. {error}";
    }
}
