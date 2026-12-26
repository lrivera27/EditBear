using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class MemberRelation
{
    public required ISymbol Declaration { get; set; }
    public required ISymbol Related { get; set; }
}
