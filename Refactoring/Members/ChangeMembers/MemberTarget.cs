using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class MemberTarget
{
    public required RefactoringProject Project { get; set; }
    public required MemberArguments Options { get; set; }
    public required ISymbol Member { get; set; }
    public required HashSet<ISymbol> Family { get; set; }
    public string? Destination { get; set; }
}
