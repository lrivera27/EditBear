using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ThreadWork
{
    public required RefactoringPlan Plan { get; set; }
    public required MemberRequest Request { get; set; }
    public required ITypeSymbol Type { get; set; }
    public required List<BindingCheck> Checks { get; set; }
    public Queue<IMethodSymbol> Pending { get; } = new();
    public HashSet<ISymbol> Visited { get; } = new(SymbolEqualityComparer.Default);
    public HashSet<ISymbol> Sources { get; } = new(SymbolEqualityComparer.Default);
    public Dictionary<ISymbol, HashSet<ISymbol>> Edges { get; } = new(SymbolEqualityComparer.Default);
}
