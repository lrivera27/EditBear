using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactor;

internal static class CompilationTrees
{
    private const int MinimumBatchSize = 128;

    public static CSharpCompilation Replace(
        CSharpCompilation compilation,
        Dictionary<SyntaxTree, SyntaxTree> replacements)
    {
        // For many files, rebuild the ordered list once instead of copying it for every tree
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
}
