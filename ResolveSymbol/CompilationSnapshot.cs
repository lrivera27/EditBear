using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal class CompilationSnapshot
{
    private readonly ConcurrentDictionary<SyntaxTree, SemanticModel> _models = new();

    public CSharpCompilation Compilation { get; }

    public CompilationSnapshot(CSharpCompilation compilation)
    {
        Compilation = compilation;
    }

    // Even unchanged trees can bind differently after a change in another file
    public SemanticModel GetSemanticModel(SyntaxTree tree)
    {
        return _models.GetOrAdd(tree, static (source, compilation) => compilation.GetSemanticModel(source), Compilation);
    }
}
