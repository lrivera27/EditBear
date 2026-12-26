using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public static class ThreadSyntaxExtensions
{
    public static bool WithinCallback(this SyntaxNode node)
    {
        return node
            .Ancestors()
            .Any(n => n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
    }
}
