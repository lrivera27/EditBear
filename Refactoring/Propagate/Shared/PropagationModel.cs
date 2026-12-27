using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class PropagationModel
{
    public required ClassDeclarationSyntax Declaration { get; set; }
    public required INamedTypeSymbol Type { get; set; }
}
