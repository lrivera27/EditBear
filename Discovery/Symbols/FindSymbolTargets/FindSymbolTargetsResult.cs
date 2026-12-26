using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class FindSymbolTargetsResult
{
    public required string Selector { get; set; }

    // Bare names have no member count. A missing qualified declaration has zero
    public int? MemberCount { get; set; }
    public string? AmbiguousOwner { get; set; }
    public HashSet<ISymbol> Symbols { get; set; } = new(SymbolEqualityComparer.Default);
}
