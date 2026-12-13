using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Propagate;

internal class PropertyProjection(string model, string dto, string scope, string name)
{
    internal static string NamespaceOf(ClassDeclarationSyntax model)
    {
        return model.Parent is BaseNamespaceDeclarationSyntax scope ? scope.Name.ToString() : string.Empty;
    }

    public SourceEditContent Add(string source)
    {
        var parsed = CSharpMethod.Parse(source);
        if (parsed.Node is not { } root)
        {
            return new SourceEditContent { Error = parsed.Error };
        }

        var members = root.Members is [BaseNamespaceDeclarationSyntax space] ? space.Members : root.Members;
        if (members is not [ClassDeclarationSyntax { TypeParameterList: null } mapper]
            || NamespaceOf(mapper) != scope
            || root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(directive => directive.Alias != null)
            || mapper.Members.Any(member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
        {
            return new SourceEditContent { Error = "Choose one mapping class in the same namespace without aliases or nested types." };
        }

        var text = root.SyntaxTree.GetText();
        var changes = new List<TextChange>();
        foreach (var method in mapper.Members.OfType<MethodDeclarationSyntax>())
        {
            var target = method.ReturnType.ToString();
            var input = target == dto ? model : dto;
            if ((target != model && target != dto) || !method.ParameterList.Parameters.Any(p => p.Type?.ToString() == input))
            {
                continue;
            }

            var value = method.Body?.Statements is [ReturnStatementSyntax statement] ? statement.Expression : method.ExpressionBody?.Expression;
            if (method.TypeParameterList != null || method.ParameterList.Parameters is not [var parameter]
                || value is not ObjectCreationExpressionSyntax { Initializer: { Expressions.Count: > 0 } initializer } creation
                || creation.Type.ToString() != target || creation.ArgumentList?.Arguments.Count > 0
                || !initializer.Expressions.All(item => IsDirectAssignment(item, parameter.Identifier)))
            {
                return new SourceEditContent { Error = $"Use a direct projection such as new {target} {{ Id = item.Id }} in '{method.Identifier}'." };
            }

            var assignment = $"{name} = {parameter.Identifier}.{name}";
            var insertion = InsertAssignment(text, initializer, assignment);
            changes.Add(insertion);
        }

        if (changes.Count == 0)
        {
            return new SourceEditContent { Error = $"No direct mapping between {model} and {dto}." };
        }

        var updated = text.WithChanges(changes).ToString();
        var error = CSharpMethod.Parse(updated).Error;
        return error.Length == 0
            ? new SourceEditContent { RemainingSource = updated }
            : new SourceEditContent { Error = error };
    }

    private bool IsDirectAssignment(ExpressionSyntax item, SyntaxToken parameter)
    {
        return item is AssignmentExpressionSyntax
        {
            Left: IdentifierNameSyntax left,
            Right: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver },
        } && item.IsKind(SyntaxKind.SimpleAssignmentExpression)
            && left.Identifier.ValueText != name && receiver.Identifier.ValueText == parameter.ValueText;
    }

    private static TextChange InsertAssignment(SourceText text, InitializerExpressionSyntax initializer, string assignment)
    {
        var last = initializer.Expressions[^1];
        var end = initializer.Expressions.GetWithSeparators().Last();
        var newline = end.GetTrailingTrivia().LastOrDefault();
        if (!newline.IsKind(SyntaxKind.EndOfLineTrivia))
        {
            var insertion = new TextSpan(last.Span.End, 0);
            return new TextChange(insertion, ", " + assignment);
        }

        // Keep trailing comments with the original assignment and preserve the trailing comma style
        var line = text.Lines.GetLineFromPosition(last.SpanStart);
        var span = TextSpan.FromBounds(last.Span.End, end.FullSpan.End);
        var trailing = text.ToString(span);
        var next = SourceIndentation.Leading(line) + assignment;
        var replacement = end.IsToken ? trailing + next + "," : "," + trailing + next;
        var lineBreak = newline.ToString();
        return new TextChange(span, replacement + lineBreak);
    }
}
