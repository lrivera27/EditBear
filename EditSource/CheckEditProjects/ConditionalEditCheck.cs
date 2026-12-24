using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal static class ConditionalEditCheck
{
    // Bound the work even when every combination activates a different set of callers
    private const int MaximumSymbols = 4;
    private const int MaximumParallelChecks = 4;
    private const int MinimumBatchSize = 128;

    public static string Validate(RefactorProject project, List<EditSourceRequest> requests)
    {
        var updated = project.Snapshot.Compilation;
        if (updated.References.OfType<CompilationReference>().Any())
        {
            return project.Incomplete + " Cannot check conditional code across project references. No files written.";
        }

        if (!SupportsChanges(project, requests))
        {
            return project.Incomplete + " In files containing #if use file-wide --replace. No files written.";
        }

        var trees = project.Original.SyntaxTrees.Where(HasConditions).ToList();
        if (trees.Count == 0 || trees.Count != updated.SyntaxTrees.Count(HasConditions))
        {
            return project.Incomplete + " Keep preprocessor directives unchanged. No files written.";
        }

        var names = trees.SelectMany(Symbols).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (names.Count > MaximumSymbols)
        {
            return project.Incomplete + $" No files written. An edit can check up to {MaximumSymbols} conditional symbols.";
        }

        var sources = new List<ConditionalSource>();
        foreach (var tree in trees)
        {
            if (project.Find(tree.FilePath) is not { } planned)
            {
                return project.Incomplete;
            }

            sources.Add(new ConditionalSource(tree, planned));
        }

        var error = CheckConfigurations(project, sources, names);
        if (error != null)
        {
            return error;
        }

        if (sources.FirstOrDefault(source => source.HasUncheckedBranches) is { } uncovered)
        {
            return $"Review conditional compilation in '{uncovered.Original.FilePath}'. A branch is unreachable. No files written.";
        }

        return string.Empty;
    }

    private static bool SupportsChanges(RefactorProject project, List<EditSourceRequest> requests)
    {
        foreach (var request in requests)
        {
            if (request.Changes.Any(change => change.RequiresCSharpModel || change.DependencyPosition != null))
            {
                return false;
            }

            // A syntax or symbol selector from the default branch may miss an alternate declaration
            var tree = project.Find(request.SourcePath);
            if (tree == null || HasConditions(tree) && request.Changes.Any(change =>
                change.Operation != EditOperation.Replace || change.Selector != null))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool HasConditions(SyntaxTree tree)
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

    private static string? CheckConfigurations(
        RefactorProject project,
        List<ConditionalSource> sources,
        List<string> names)
    {
        // Each alternative needs a compilation. Limit how many can be live at once
        var configurations = 1 << names.Count;
        var errors = new string?[configurations];
        var workers = Math.Min(Environment.ProcessorCount, MaximumParallelChecks);
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers };
        Parallel.For(0, configurations, options, (mask, loop) =>
        {
            var enabled = names.Where((name, index) => (mask & (1 << index)) != 0).ToList();
            var error = CheckConfiguration(project, sources, enabled);
            if (error.Length == 0)
            {
                return;
            }

            // Break still checks every earlier mask, preserving the original diagnostic order
            errors[mask] = error;
            loop.Break();
        });

        return errors.FirstOrDefault(error => error != null);
    }

    private static string CheckConfiguration(
        RefactorProject project,
        List<ConditionalSource> sources,
        List<string> enabled)
    {
        var originals = new Dictionary<SyntaxTree, SyntaxTree>();
        var updates = new Dictionary<SyntaxTree, SyntaxTree>();
        foreach (var source in sources)
        {
            var original = Configure(source.Original, enabled);
            var updated = source.Original == source.Updated ? original : Configure(source.Updated, enabled);
            var issue = source.Check(original, updated);
            if (issue.Length > 0)
            {
                return issue;
            }

            if (enabled.Count == 0)
            {
                continue;
            }

            originals.Add(source.Original, original);
            updates.Add(source.Updated, updated);
        }

        var before = ReplaceTrees(project.Original, originals);
        var after = ReplaceTrees(project.Snapshot.Compilation, updates);
        var error = CompilerCheck.NewErrors(before, after);
        return error.Length == 0 || enabled.Count == 0 ? error : $"Compiler check failed with {string.Join(", ", enabled)} defined. {error}";
    }

    private static CSharpCompilation ReplaceTrees(
        CSharpCompilation compilation,
        Dictionary<SyntaxTree, SyntaxTree> replacements)
    {
        // For many conditional files, rebuild the ordered list once instead of copying it for every tree
        if (replacements.Count >= MinimumBatchSize)
        {
            var ordered = compilation.SyntaxTrees.Select(tree => replacements.GetValueOrDefault(tree, tree));
            var empty = compilation.RemoveAllSyntaxTrees();
            return empty.AddSyntaxTrees(ordered);
        }

        foreach (var pair in replacements)
        {
            compilation = compilation.ReplaceSyntaxTree(pair.Key, pair.Value);
        }

        return compilation;
    }

    private static SyntaxTree Configure(SyntaxTree tree, List<string> enabled)
    {
        if (enabled.Count == 0)
        {
            return tree;
        }

        var options = (CSharpParseOptions)tree.Options;
        var configured = options.WithPreprocessorSymbols(enabled);
        var text = tree.GetText();
        return CSharpSyntaxTree.ParseText(text, configured, tree.FilePath);
    }
}
