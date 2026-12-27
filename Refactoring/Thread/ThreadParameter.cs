using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ThreadParameter
{
    public required IMethodSymbol Method { get; set; }
    public required string Selector { get; set; }
    public required string Name { get; set; }
    public required INamedTypeSymbol Type { get; set; }
    public required ExpressionSyntax Placeholder { get; set; }
}
