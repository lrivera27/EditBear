using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ForwardedCall
{
    public required IMethodSymbol Caller { get; set; }
    public required IMethodSymbol Target { get; set; }
    public required RefactoringEdit Edit { get; set; }
    public IParameterSymbol? Source { get; set; }
}
