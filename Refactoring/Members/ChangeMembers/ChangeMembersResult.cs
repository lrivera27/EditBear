using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ChangeMembersResult
{
    public int MemberCount { get; set; }
    public IMethodSymbol? RenamedMethod { get; set; }
    public List<RefactoringEdit> Edits { get; set; } = [];
    public List<BindingCheck> Checks { get; set; } = [];
    public List<INamedTypeSymbol> Interfaces { get; set; } = [];
    public int Declarations { get; set; }
    public int Calls { get; set; }
    public int Other { get; set; }
    public int Replacements { get; set; }
}
