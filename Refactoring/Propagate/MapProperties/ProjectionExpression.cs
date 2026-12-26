using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ProjectionExpression
{
    public bool IsDirect(string expression, string input, bool allowTransform)
    {
        if (expression == input)
            return true;

        if (!allowTransform)
            return false;

        var form = expression.Replace(input, "value");

        return expression != form && Transform(form, input) == expression;
    }

    public string? Transform(string expression, string input)
    {
        var syntax = SyntaxFactory.ParseExpression(expression);

        if (syntax.ContainsDiagnostics || syntax.ContainsDirectives)
            return null;

        var nonWhitespace = syntax
            .DescendantTrivia()
            .Any(trivia => !trivia.IsKind(SyntaxKind.WhitespaceTrivia));

        if (nonWhitespace)
            return null;

        var supported = syntax
            .DescendantNodesAndSelf()
            .All(Supported);

        if (!supported)
            return null;

        var names = syntax
            .DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Where(name => name.Parent is not MemberAccessExpressionSyntax access || access.Name != name)
            .ToList();

        if (names.Count == 0 || names.Any(name => name.Identifier.ValueText != "value"))
            return null;

        var replacement = SyntaxFactory.ParseExpression(input);

        return syntax
            .ReplaceNodes(names, (name, _) => replacement.WithTriviaFrom(name))
            .ToString();
    }

    private bool Supported(SyntaxNode node)
    {
        if (node.IsKind(SyntaxKind.PreDecrementExpression) || node.IsKind(SyntaxKind.PreIncrementExpression))
            return false;

        return node is ConditionalExpressionSyntax or IdentifierNameSyntax or BinaryExpressionSyntax
            or ParenthesizedExpressionSyntax or LiteralExpressionSyntax or MemberAccessExpressionSyntax
            or InvocationExpressionSyntax or ArgumentListSyntax or ArgumentSyntax or PrefixUnaryExpressionSyntax;
    }
}
