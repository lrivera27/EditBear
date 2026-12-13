using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal class SymbolResolution
{
    public CSharpCompilation Compilation { get; }
    public ISymbol Target { get; }
    public Dictionary<SyntaxToken, ISymbol> Declarations { get; } = [];
    public Dictionary<SyntaxToken, ISymbol> References { get; } = [];
    public List<string> Interfaces { get; } = [];
    public string Incomplete { get; set; } = string.Empty;
    public string RenameRestriction { get; set; } = string.Empty;

    public SymbolResolution(CSharpCompilation compilation, ISymbol target)
    {
        Compilation = compilation;
        Target = target;
    }
}
