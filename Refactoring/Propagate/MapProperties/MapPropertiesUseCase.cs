using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class MapPropertiesUseCase(PropagationLayout layout)
    : IUseCase<MapPropertiesRequest, List<RefactoringEdit>>
{
    public Result<List<RefactoringEdit>> Execute(MapPropertiesRequest request)
    {
        // Plan every matching method in file and source order
        var edits = new List<RefactoringEdit>();
        var used = new HashSet<string>();

        foreach (var tree in request.Mappers)
        {
            var planned = MapFile(request, tree);

            if (planned is not Result<MapperEdits>.Success { Value: var file })
                return planned.PropagateFailure<List<RefactoringEdit>>();

            // Each explicit file must contain at least one direct mapping
            if (!request.Discover && file.Edits.Count == 0)
                return new Result<List<RefactoringEdit>>.Failure($"No direct mapping in {tree.FilePath}.");

            edits.AddRange(file.Edits);
            used.UnionWith(file.UsedOverrides);
        }

        // Require a mapping and account for every requested transformation
        if (edits.Count == 0 || used.Count != request.Overrides.Count)
            return new Result<List<RefactoringEdit>>.Failure("Missing mapping or unused --set.");

        return new Result<List<RefactoringEdit>>.Success(edits);
    }

    private Result<MapperEdits> MapFile(MapPropertiesRequest request, SyntaxTree tree)
    {
        var semantic = request.Project.Model(tree);
        var methods = tree
            .GetRoot()
            .DescendantNodes()
            .OfType<MethodDeclarationSyntax>();
        var file = new MapperEdits();

        foreach (var method in methods)
        {
            var symbol = semantic.GetDeclaredSymbol(method);

            if (symbol == null || !MapsBetweenModels(symbol, request.Types))
                continue;

            if (symbol.Parameters.Length != 1)
                return new Result<MapperEdits>.Failure($"Choose one input for {symbol}.");

            var initializer = FindInitializer(semantic, method, symbol);

            if (initializer == null)
                return new Result<MapperEdits>.Failure($"Unsupported projection {symbol}.");

            var parameter = method.ParameterList.Parameters[0].Identifier.Text;
            var error = CheckAssignments(request, initializer, parameter, symbol);

            if (error != null)
                return new Result<MapperEdits>.Failure(error);

            var assignments = CreateAssignments(request, symbol.ReturnType.Name, parameter);

            if (assignments is not Result<ProjectionAssignments>.Success { Value: var additions })
                return assignments.PropagateFailure<MapperEdits>();

            var edits = InsertAssignments(initializer, additions.Values, request.Project);
            file.Edits.AddRange(edits);
            file.UsedOverrides.UnionWith(additions.UsedOverrides);
        }

        return new Result<MapperEdits>.Success(file);
    }

    private bool MapsBetweenModels(IMethodSymbol symbol, List<INamedTypeSymbol> types)
    {
        var comparer = SymbolEqualityComparer.Default;

        if (!types.Contains(symbol.ReturnType, comparer))
            return false;

        var source = types.FirstOrDefault(type => !comparer.Equals(type, symbol.ReturnType));

        return source != null && symbol.Parameters.Any(parameter => comparer.Equals(parameter.Type, source));
    }

    private InitializerExpressionSyntax? FindInitializer(
        SemanticModel semantic,
        MethodDeclarationSyntax method,
        IMethodSymbol symbol)
    {
        if (method.ReturnType is not IdentifierNameSyntax)
            return null;

        var body = method.ExpressionBody?.Expression
            ?? (method.Body?.Statements is [ReturnStatementSyntax single] ? single.Expression : null);

        if (body is not BaseObjectCreationExpressionSyntax { Initializer: { } initializer })
            return null;

        var type = semantic.GetTypeInfo(body).Type;

        return SymbolEqualityComparer.Default.Equals(type, symbol.ReturnType) ? initializer : null;
    }

    private string? CheckAssignments(
        MapPropertiesRequest request,
        InitializerExpressionSyntax initializer,
        string parameter,
        IMethodSymbol symbol)
    {
        var assignments = initializer.Expressions
            .OfType<AssignmentExpressionSyntax>()
            .ToList();

        if (assignments.Count != initializer.Expressions.Count)
            return "Unsupported or duplicate assignments.";

        var names = new HashSet<string>(request.Properties);

        foreach (var assignment in assignments)
        {
            var name = assignment.Left.ToString();

            if (!names.Add(name))
                return "Unsupported or duplicate assignments.";
        }

        foreach (var assignment in assignments)
        {
            var input = parameter + "." + assignment.Left;
            var right = assignment.Right.ToString();

            if (!IsDirectProjection(right, input, request.Multiple))
                return $"Expected direct projection in {symbol}.";
        }

        return null;
    }

    private Result<ProjectionAssignments> CreateAssignments(MapPropertiesRequest request, string target, string parameter)
    {
        var assignments = new ProjectionAssignments();

        foreach (var property in request.Properties)
        {
            var key = $"{target}.{property}";
            var input = $"{parameter}.{property}";

            if (!request.Overrides.TryGetValue(key, out var transform))
            {
                assignments.Values.Add($"{property} = {input}");

                continue;
            }

            var value = Transform(transform, input);

            if (value == null)
                return new Result<ProjectionAssignments>.Failure($"Unsupported transformation for {key}.");

            assignments.Values.Add($"{property} = {value}");
            assignments.UsedOverrides.Add(key);
        }

        return new Result<ProjectionAssignments>.Success(assignments);
    }

    private List<RefactoringEdit> InsertAssignments(
        InitializerExpressionSyntax initializer,
        List<string> values,
        RefactoringProject project)
    {
        var last = initializer.Expressions.LastOrDefault();
        var end = last?.Span.End ?? initializer.OpenBraceToken.Span.End;
        var indent = layout.MultilineIndent(initializer, initializer.OpenBraceToken, initializer.CloseBraceToken);

        if (indent == null)
        {
            var prefix = last == null ? " " : ", ";
            var inline = prefix + string.Join(", ", values);

            return [RefactoringEdit.Insert(initializer, end, inline)];
        }

        var newline = project.Newline(initializer);
        var trailing = last != null && initializer.Expressions.SeparatorCount == initializer.Expressions.Count;
        var suffix = trailing ? "," : "";
        var source = initializer.SyntaxTree.GetText();
        var position = source.Lines.GetLineFromPosition(initializer.CloseBraceToken.SpanStart).Start;

        if (last != null && position < end)
        {
            var line = source.Lines.GetLineFromPosition(last.SpanStart);
            var spacing = layout.LeadingWhitespace(line);
            var separator = "," + newline + spacing;
            var extension = separator + string.Join(separator, values);

            return [RefactoringEdit.Insert(initializer, end, extension)];
        }

        var text = indent + string.Join("," + newline + indent, values) + suffix + newline;
        var insertion = RefactoringEdit.Insert(initializer, position, text);

        if (trailing || last == null)
            return [insertion];

        return [RefactoringEdit.Insert(initializer, end, ","), insertion];
    }

    private bool IsDirectProjection(string expression, string input, bool allowTransform)
    {
        if (expression == input)
            return true;

        if (!allowTransform)
            return false;

        var form = expression.Replace(input, "value");

        return expression != form && Transform(form, input) == expression;
    }

    private string? Transform(string expression, string input)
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
            .All(SupportedExpression);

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

    private bool SupportedExpression(SyntaxNode node)
    {
        if (node.IsKind(SyntaxKind.PreDecrementExpression) || node.IsKind(SyntaxKind.PreIncrementExpression))
            return false;

        return node is ConditionalExpressionSyntax or IdentifierNameSyntax or BinaryExpressionSyntax
            or ParenthesizedExpressionSyntax or LiteralExpressionSyntax or MemberAccessExpressionSyntax
            or InvocationExpressionSyntax or ArgumentListSyntax or ArgumentSyntax or PrefixUnaryExpressionSyntax;
    }
}
