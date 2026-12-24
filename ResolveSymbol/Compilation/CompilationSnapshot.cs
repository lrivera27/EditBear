using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal class CompilationSnapshot
{
    private readonly ConcurrentDictionary<SyntaxTree, SemanticModel> _models = new();
    private bool _declarationsPrepared;

    public CSharpCompilation Compilation { get; }

    public CompilationSnapshot(CSharpCompilation compilation)
    {
        Compilation = compilation;
    }

    public void PrepareDeclarations(int fileCount)
    {
        if (_declarationsPrepared || fileCount < 2 || Environment.ProcessorCount == 1)
        {
            return;
        }

        // Avoid binding the whole project up front for a sparse edit
        var untouched = Compilation.SyntaxTrees.Length - fileCount;
        if (fileCount < untouched)
        {
            return;
        }

        // Complete shared declarations once before parallel readers compete to bind them
        // Each method and the final compilation still get their own diagnostic checks
        Compilation.GetDeclarationDiagnostics();
        _declarationsPrepared = true;
    }

    // Even unchanged trees can bind differently after a change in another file
    public SemanticModel GetSemanticModel(SyntaxTree tree)
    {
        return _models.GetOrAdd(tree, static (source, compilation) => compilation.GetSemanticModel(source), Compilation);
    }
}
