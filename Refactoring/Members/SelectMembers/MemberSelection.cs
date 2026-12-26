using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class MemberSelection
{
    public required RefactoringProject Project { get; set; }
    public required List<ISymbol> Members { get; set; }
}
