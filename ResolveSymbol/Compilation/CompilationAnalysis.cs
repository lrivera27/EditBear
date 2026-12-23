using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal static class CompilationAnalysis
{
    public static IReadOnlyList<T> AnalyzeFiles<T>(this CSharpCompilation compilation, Func<SyntaxTree, T> analyze)
    {
        var trees = compilation.SyntaxTrees;
        if (trees.Length == 1)
        {
            return [analyze(trees[0])];
        }

        // Keep diagnostics and references in source order regardless of completion order
        var results = new T[trees.Length];
        Parallel.For(0, trees.Length, index => results[index] = analyze(trees[index]));
        return results;
    }
}
