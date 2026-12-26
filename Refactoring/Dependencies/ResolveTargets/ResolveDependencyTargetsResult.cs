using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveDependencyTargetsResult
{
    public required Dictionary<INamedTypeSymbol, ClassDeclarationSyntax> Targets { get; set; }
}
