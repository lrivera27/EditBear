using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class DeclarationChanges
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public List<INamedTypeSymbol> Interfaces { get; set; } = [];
    public int Count { get; set; }
}
