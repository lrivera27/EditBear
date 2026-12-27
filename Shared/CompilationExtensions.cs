using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear;

public static class CompilationExtensions
{
    private const int MultipleReplacements = 2;

    public static CSharpCompilation WithUpdatedTrees(
        this CSharpCompilation compilation,
        IReadOnlyDictionary<SyntaxTree, SyntaxTree> updates)
    {
        if (updates.Count == 0)
            return compilation;

        var trees = compilation.SyntaxTrees;
        var candidates = updates.Count < trees.Length ? updates.Keys : trees;
        var affected = candidates
            .Where(tree => updates.TryGetValue(tree, out var next) && tree != next)
            .Where(compilation.ContainsSyntaxTree)
            .Take(MultipleReplacements)
            .ToArray();

        if (affected.Length == 0)
            return compilation;

        if (affected is [var only])
            return compilation.ReplaceSyntaxTree(only, updates[only]);

        // Install the batch once in source order, keeping the unchanged trees
        var ordered = trees.Select(tree => updates.GetValueOrDefault(tree, tree));
        var empty = compilation.RemoveAllSyntaxTrees();

        return empty.AddSyntaxTrees(ordered);
    }
}
