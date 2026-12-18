using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Propagate;

internal class PropertyProjection(
    string model,
    string dto,
    string scope,
    List<string> names,
    PropagateRequest request)
{
    private readonly HashSet<string> _applied = new(StringComparer.Ordinal);

    public string? UnusedTransform => request.Transforms.Keys.FirstOrDefault(key => !_applied.Contains(key));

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
                || value is not BaseObjectCreationExpressionSyntax { Initializer: { Expressions.Count: > 0 } initializer } creation
                || creation.ArgumentList?.Arguments.Count > 0 || !CreatesTarget(creation, target)
                || !initializer.Expressions.All(item => IsProjectionAssignment(item, parameter.Identifier)))
            {
                return new SourceEditContent { Error = $"Use a direct projection such as new {target} {{ Id = item.Id }} in '{method.Identifier}'." };
            }

            var assignments = new List<string>();
            foreach (var name in names)
            {
                var inputMember = $"{parameter.Identifier}.{name}";
                var key = $"{target}.{name}";
                var expression = ValueExpression(key, inputMember);
                if (expression == null)
                {
                    return new SourceEditContent { Error = $"For '{key}', supply one C# expression using value, e.g. 'value.Trim()'." };
                }

                assignments.Add($"{name} = {expression}");
            }

            var insertion = InsertAssignments(text, initializer, assignments);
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

    private string? ValueExpression(string key, string inputMember)
    {
        if (!request.Transforms.TryGetValue(key, out var transform))
        {
            return inputMember;
        }

        var expression = SyntaxFactory.ParseExpression(transform);
        if (expression.ContainsDiagnostics || expression.ContainsDirectives
            || transform.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0
            || expression.DescendantTrivia().Any(SourceComments.IsComment)
            || expression.DescendantNodesAndSelf().Any(UnsupportedTransform))
        {
            return null;
        }

        // Substitute only free value references, never a string, named argument or member name
        var values = expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Where(node => node.Identifier.Text == "value" && IsInputName(node))
            .ToList();
        if (values.Count == 0)
        {
            return null;
        }

        var input = SyntaxFactory.ParseExpression(inputMember);
        var result = expression.ReplaceNodes(values, (node, _) => input.WithTriviaFrom(node));
        _applied.Add(key);
        return result.ToString();
    }

    private static bool IsInputName(IdentifierNameSyntax node)
    {
        return node.Parent is not (NameColonSyntax or MemberBindingExpressionSyntax)
            && !(node.Parent is MemberAccessExpressionSyntax member && member.Name == node);
    }

    private bool CreatesTarget(BaseObjectCreationExpressionSyntax creation, string target)
    {
        return creation is ObjectCreationExpressionSyntax explicitType
            ? explicitType.Type.ToString() == target
            : request.CheckProject;
    }

    private bool IsProjectionAssignment(ExpressionSyntax item, SyntaxToken parameter)
    {
        if (item is not AssignmentExpressionSyntax { Left: IdentifierNameSyntax left } assignment
            || !item.IsKind(SyntaxKind.SimpleAssignmentExpression) || names.Contains(left.Identifier.ValueText))
        {
            return false;
        }

        var value = assignment.Right;
        if (value is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver })
        {
            return receiver.Identifier.ValueText == parameter.ValueText;
        }

        // Checked mappings can retain computations on input properties, including earlier --set transforms
        if (!request.CheckProject || value.DescendantNodesAndSelf().Any(UnsupportedTransform))
        {
            return false;
        }

        var inputs = value.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(IsInputName).ToList();
        return inputs.Count > 0 && inputs.All(node => node.Identifier.ValueText == parameter.ValueText
            && node.Parent is MemberAccessExpressionSyntax member && member.Expression == node);
    }

    private static bool UnsupportedTransform(SyntaxNode node)
    {
        return node is AnonymousFunctionExpressionSyntax or AssignmentExpressionSyntax or QueryExpressionSyntax
            or DeclarationExpressionSyntax or VariableDesignationSyntax
            || node is ArgumentSyntax argument && argument.RefKindKeyword.RawKind != 0
            || node.IsKind(SyntaxKind.PostIncrementExpression) || node.IsKind(SyntaxKind.PostDecrementExpression)
            || node.IsKind(SyntaxKind.PreIncrementExpression) || node.IsKind(SyntaxKind.PreDecrementExpression);
    }

    private static TextChange InsertAssignments(
        SourceText text,
        InitializerExpressionSyntax initializer,
        List<string> assignments)
    {
        var last = initializer.Expressions[^1];
        var end = initializer.Expressions.GetWithSeparators().Last();
        var newline = end.GetTrailingTrivia().LastOrDefault();
        if (!newline.IsKind(SyntaxKind.EndOfLineTrivia))
        {
            var insertion = new TextSpan(last.Span.End, 0);
            return new TextChange(insertion, ", " + string.Join(", ", assignments));
        }

        // Keep trailing comments with the original assignment and preserve the trailing comma style
        var line = text.Lines.GetLineFromPosition(last.SpanStart);
        var span = TextSpan.FromBounds(last.Span.End, end.FullSpan.End);
        var trailing = text.ToString(span);
        var lineBreak = newline.ToString();
        var indent = SourceIndentation.Leading(line);
        var next = indent + string.Join("," + lineBreak + indent, assignments);
        var replacement = end.IsToken ? trailing + next + "," : "," + trailing + next;
        return new TextChange(span, replacement + lineBreak);
    }
}
