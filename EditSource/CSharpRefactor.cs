using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class CSharpRefactor
{
    internal static SourceEditContent Rename(string source, string methodName, string oldName, string newName)
    {
        if (!CSharpMethod.TryFind(source, methodName, out var method, out var error))
        {
            return Failure(error);
        }

        if (!IsName(oldName) || !IsUnusedName(method, newName))
        {
            return Failure("Use simple identifiers and a new name unused in the method.");
        }

        // Parameter names can be referenced by named arguments in other files
        var body = method.Body;
        var declarations = body?.Statements.OfType<LocalDeclarationStatementSyntax>()
            .SelectMany(statement => statement.Declaration.Variables)
            .Where(variable => variable.Identifier.ValueText == oldName)
            .ToList();
        if (body == null || declarations is not [var local])
        {
            return Failure($"Choose one local declared directly in '{methodName}'.");
        }

        var changes = new List<TextChange>();
        foreach (var token in body.DescendantTokens().Where(token => IsIdentifier(token, oldName)))
        {
            if (token.Text != oldName || (token != local.Identifier && !IsSimpleUse(token, local, body)))
            {
                return Failure($"Cannot safely identify every use of '{oldName}'.");
            }

            changes.Add(new TextChange(token.Span, newName));
        }

        return new SourceEditContent { RemainingSource = method.SyntaxTree.GetText().WithChanges(changes).ToString() };
    }

    private static bool IsSimpleUse(SyntaxToken token, VariableDeclaratorSyntax local, BlockSyntax body)
    {
        if (token.SpanStart <= local.Span.End || token.Parent is not IdentifierNameSyntax identifier)
        {
            return false;
        }

        // Reject member names, inferred names, caller argument expressions and nested scopes
        var parent = identifier.Parent;
        while (IsCalculationOperator(parent) || parent is PostfixUnaryExpressionSyntax or AssignmentExpressionSyntax)
        {
            parent = parent!.Parent;
        }

        return parent is ReturnStatementSyntax or ExpressionStatementSyntax && parent.Parent == body;
    }

    internal static SourceEditContent Extract(string source, string methodName, string newName, string newline)
    {
        if (!CSharpMethod.TryFind(source, methodName, out var method, out var error))
        {
            return Failure(error);
        }

        if (method.Parent is not ClassDeclarationSyntax owner || owner.Modifiers.Any(SyntaxKind.PartialKeyword)
            || owner.BaseList != null || !IsUnusedName(method.SyntaxTree.GetRoot(), newName))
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

        var arguments = string.Join(", ", parameters.Select(parameter => parameter.Identifier.Text));
        var signature = string.Join(", ", parameters.Select(parameter => $"{parameter.Type} {parameter.Identifier.Text}"));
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
        var edited = text.WithChanges(
            new TextChange(expression.Span, call),
            new TextChange(new TextSpan(position, 0), spacing + helper + newline));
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

    private static bool IsUnusedName(SyntaxNode scope, string name)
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

    private static SourceEditContent Failure(string error)
    {
        return new SourceEditContent { Error = error };
    }
}
