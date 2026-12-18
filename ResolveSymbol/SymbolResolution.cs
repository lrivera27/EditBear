using Microsoft.CodeAnalysis;

namespace EditBear.ResolveSymbol;

internal class SymbolResolution
{
    public CompilationSnapshot Snapshot { get; }
    public ISymbol Target { get; }
    public HashSet<ISymbol> Family { get; set; } = new(SymbolEqualityComparer.Default);
    public Dictionary<SyntaxToken, ISymbol> Declarations { get; } = [];
    public List<SyntaxToken> References { get; } = [];
    public List<string> Interfaces { get; } = [];
    public string Incomplete { get; set; } = string.Empty;
    public string RenameRestriction { get; set; } = string.Empty;

    public SymbolResolution(CompilationSnapshot snapshot, ISymbol target)
    {
        Snapshot = snapshot;
        Target = target;
    }
}
