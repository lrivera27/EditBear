using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class TestInvocation
{
    public required MethodDeclarationSyntax Method { get; set; }
    public required InvocationExpressionSyntax Call { get; set; }
    public required string Path { get; set; }
    public INamedTypeSymbol? Fixture { get; set; }
}
