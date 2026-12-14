using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class CSharpRefactor
{
    internal static SourceEditContent Extract(string source, string methodName, string newName, string newline)
    {
        var parsed = CSharpMethod.Parse(source);
        if (parsed.Node is not { } root)
        {
            return Failure(parsed.Error);
        }

        var lookup = CSharpMethod.Find(root, methodName);
        if (lookup.Node is not { } method)
        {
            return Failure(lookup.Error);
        }

        if (!CanAddHelper(method, newName))
        {
            return Failure("Choose an unused helper name in a non-partial class without a base list.");
        }

        var parameters = method.ParameterList.Parameters;
        var expression = method.ExpressionBody?.Expression;
        if (method.Body?.Statements is [ReturnStatementSyntax result])
        {
            expression = result.Expression;
        }

        if (expression == null || method.ReturnType is not PredefinedTypeSyntax returnType
            || returnType.Keyword.IsKind(SyntaxKind.VoidKeyword) || method.Modifiers.Any(SyntaxKind.AsyncKeyword)
            || parameters.Any(parameter => parameter.Type is not PredefinedTypeSyntax || parameter.Modifiers.Count > 0
                || parameter.AttributeLists.Count > 0 || parameter.Default != null)
            || !IsCalculation(expression, parameters))
        {
            return Failure("Extract a single return expression using only literals and simple built-in parameters.");
        }

        var argumentNames = parameters.Select(parameter => parameter.Identifier.Text);
        var arguments = string.Join(", ", argumentNames);
        var declarations = parameters.Select(parameter => $"{parameter.Type} {parameter.Identifier.Text}");
        var signature = string.Join(", ", declarations);
        var call = $"{newName}({arguments})";
        if (expression.GetFirstToken().GetPreviousToken().Span.End == expression.SpanStart && method.Body != null)
        {
            call = " " + call;
        }

        var text = method.SyntaxTree.GetText();
        var line = text.Lines.GetLineFromPosition(method.SpanStart);
        var indent = source[line.Start..method.SpanStart];
        if (!string.IsNullOrWhiteSpace(indent))
        {
            indent = "    ";
        }

        // Insert after trailing comments while leaving the next member's documentation in place
        var position = method.FullSpan.End;
        var helper = $"{indent}private static {returnType} {newName}({signature}) => {expression};";
        var spacing = text.Lines.GetLineFromPosition(position).Start == position ? newline : newline + newline;
        var insertion = new TextSpan(position, 0);
        var replaceExpression = new TextChange(expression.Span, call);
        var addHelper = new TextChange(insertion, spacing + helper + newline);
        var edited = text.WithChanges(replaceExpression, addHelper);
        return new SourceEditContent { RemainingSource = edited.ToString() };
    }

    private static bool IsCalculation(ExpressionSyntax expression, SeparatedSyntaxList<ParameterSyntax> parameters)
    {
        // Moving a call can change implicit caller information even when the source still compiles
        var names = parameters.Select(parameter => parameter.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
        return expression.DescendantNodesAndSelf().All(node =>
            node is LiteralExpressionSyntax || IsCalculationOperator(node)
            || node is IdentifierNameSyntax identifier && names.Contains(identifier.Identifier.ValueText));
    }

    private static bool IsCalculationOperator(SyntaxNode? node)
    {
        // The right side of "is" and "as" can be a type name that also names a value
        return node is ParenthesizedExpressionSyntax or ConditionalExpressionSyntax or PrefixUnaryExpressionSyntax or CheckedExpressionSyntax
            || node is BinaryExpressionSyntax && !node.IsKind(SyntaxKind.IsExpression) && !node.IsKind(SyntaxKind.AsExpression);
    }

    internal static bool IsUnusedName(SyntaxNode scope, string name)
    {
        return IsName(name) && !scope.DescendantTokens().Any(token => IsIdentifier(token, name));
    }

    private static bool IsIdentifier(SyntaxToken token, string name)
    {
        return token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == name;
    }

    private static bool IsName(string name)
    {
        return name.Length > 0 && char.IsAsciiLetter(name[0])
            && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_')
            && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None
            && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None;
    }

    private static bool CanAddHelper(MethodDeclarationSyntax method, string newName)
    {
        if (method.Parent is not ClassDeclarationSyntax owner || owner.Modifiers.Any(SyntaxKind.PartialKeyword)
            || owner.BaseList != null)
        {
            return false;
        }

        var root = method.SyntaxTree.GetRoot();
        return IsUnusedName(root, newName);
    }

    private static SourceEditContent Failure(string error)
    {
        return new SourceEditContent { Error = error };
    }
}
