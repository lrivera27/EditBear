using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ThreadGraph
{
    public Dictionary<ISymbol, HashSet<ISymbol>> Edges { get; set; } = new(SymbolEqualityComparer.Default);
    public HashSet<ISymbol> Sources { get; set; } = new(SymbolEqualityComparer.Default);
    public List<RefactoringEdit> Edits { get; set; } = [];
    public List<BindingCheck> Checks { get; set; } = [];
    public List<IParameterSymbol> SourceParameters { get; set; } = [];
    public int ForwardedCalls { get; set; }
}
