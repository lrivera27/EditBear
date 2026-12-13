using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ChangeSignature;

internal static class SignatureArgument
{
    public static bool IsLiteral(string type, string value)
    {
        if (SyntaxFactory.ParseExpression(value) is not LiteralExpressionSyntax literal
            || literal.ContainsDiagnostics || literal.Token.Text != value || value.Contains('\n') || value.Contains('\r'))
        {
            return false;
        }

        return MatchesLiteral(type, literal);
    }

    private static bool MatchesLiteral(string type, LiteralExpressionSyntax literal)
    {
        return type switch
        {
            "bool" => literal.Kind() is SyntaxKind.TrueLiteralExpression or SyntaxKind.FalseLiteralExpression,
            "int" => literal.Token.Value is int,
            "string" => literal.Kind() == SyntaxKind.StringLiteralExpression,
            _ => false,
        };
    }
}
