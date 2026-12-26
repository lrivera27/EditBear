using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;
using V = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Editing;

public class LocalEdit(EditSource source, LocalBindings bindings)
{
    private SemanticModel? model;

    public Result<List<TextChange>> Plan(MethodTarget method, EditOperation op)
    {
        if (method.Node is VB.MethodBlockSyntax block)
            return Basic(block, op);

        if (method.Node is not MethodDeclarationSyntax declaration)
            return new Result<List<TextChange>>.Failure("Expected a method declaration.");

        var name = op.Values[^1];

        if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
            return new Result<List<TextChange>>.Failure("Expected a valid C# identifier.");

        model ??= bindings.Bind(source);

        if (model == null)
            return new Result<List<TextChange>>.Failure("Cannot bind local with conditional compilation.");

        var error = model
            .GetDiagnostics(declaration.Span)
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

        if (error != null)
            return new Result<List<TextChange>>.Failure($"compiler errors in {method.Name}: {error}");

        if (op.Option == "--rename")
            return Rename(declaration, model, op.Values[0], name);

        if (source.Root
            .DescendantTokens()
            .Any(t => t.ValueText == name))
            return new Result<List<TextChange>>.Failure("Choose an unused method name.");

        return op.Option == "--extract-lines"
            ? new ExtractStatements(source, model).Plan(declaration, op.Values[0], name)
            : Extract(declaration, name);
    }

    private Result<List<TextChange>> Rename(MethodDeclarationSyntax method, SemanticModel semantic, string old, string name)
    {
        if (method
            .DescendantTokens()
            .Any(t => t.ValueText == name))
            return new Result<List<TextChange>>.Failure($"Choose an unused local name instead of '{name}'.");

        var declarations = method
            .DescendantNodes()
            .Where(n => n is VariableDeclaratorSyntax or ForEachStatementSyntax or SingleVariableDesignationSyntax or CatchDeclarationSyntax)
            .Select(n => semantic.GetDeclaredSymbol(n))
            .OfType<ILocalSymbol>()
            .Where(s => s.Name == old)
            .ToList();

        if (declarations.Count != 1)
            return new Result<List<TextChange>>.Failure($"Expected one unambiguous local '{old}'.");

        var local = declarations[0];
        var changes = new List<TextChange> { new(local.Locations[0].SourceSpan, name) };

        foreach (var id in method
            .DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Where(i => i.Identifier.ValueText == old))
        {
            var symbol = semantic.GetSymbolInfo(id).Symbol;

            if (!SymbolEqualityComparer.Default.Equals(local, symbol))
                continue;

            if (id
                .Ancestors()
                .OfType<InvocationExpressionSyntax>()
                .Any(i => i.Expression.ToString() == "nameof"))
                return new Result<List<TextChange>>.Failure("Cannot safely change nameof.");

            if (id.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
                || id.Parent is ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax })
                return new Result<List<TextChange>>.Failure("Cannot safely change an inferred name.");

            var reference = new TextChange(id.Span, name);
            changes.Add(reference);
        }

        return new Result<List<TextChange>>.Success(changes);
    }

    private Result<List<TextChange>> Extract(MethodDeclarationSyntax method, string name)
    {
        var parameters = method.ParameterList.Parameters;
        var expression = method.ExpressionBody?.Expression;

        if (method.Body?.Statements.Count == 1 && method.Body.Statements[0] is ReturnStatementSyntax statement)
            expression = statement.Expression;

        if (expression == null || parameters.Any(p => p.Modifiers.Count != 0))
            return new Result<List<TextChange>>.Failure("Expected a simple calculation.");

        var arguments = parameters
            .Select(p => p.Identifier.Text)
            .ToList();

        foreach (var node in expression.DescendantNodesAndSelf())
        {
            if (node is IdentifierNameSyntax identifier && arguments.Contains(identifier.Identifier.Text))
                continue;

            if (node is LiteralExpressionSyntax or ParenthesizedExpressionSyntax or BinaryExpressionSyntax
                && !node.IsKind(SyntaxKind.IsExpression) && !node.IsKind(SyntaxKind.AsExpression))
                continue;

            return new Result<List<TextChange>>.Failure("Expected simple arithmetic on parameters.");
        }

        var call = $"{name}({string.Join(", ", arguments)})";
        var before = source.Text[expression.SpanStart - 1];
        var prefix = char.IsLetterOrDigit(before) ? " " : "";
        var invocation = new TextChange(expression.Span, prefix + call);
        var indent = source.Indent(method.SpanStart);
        var line = source.Line(method.Span.End);
        var helper = $"{indent}private static {method.ReturnType} {name}{method.ParameterList} => {expression};";
        var start = Math.Min(line.End, method.FullSpan.End);
        var insertion = new TextSpan(start, 0);
        var declaration = new TextChange(insertion, source.Newline + source.Newline + helper + (start < line.End ? source.Newline : ""));

        return new Result<List<TextChange>>.Success([invocation, declaration]);
    }

    private Result<List<TextChange>> Basic(VB.MethodBlockSyntax block, EditOperation op)
    {
        if (op.Pattern || op.Option == "--extract-lines")
            return new Result<List<TextChange>>.Failure("This operation requires C#.");

        var name = op.Values[^1];
        var declaration = block.SubOrFunctionStatement;
        var names = declaration.ParameterList?.Parameters
            .Select(p => p.Identifier.Identifier.ValueText)
            .ToList() ?? [];
        var resolved = ResolveBasicLocals(block, names, name);

        if (resolved is not Result<Dictionary<string, SyntaxToken>>.Success { Value: var locals })
            return resolved.PropagateFailure<List<TextChange>>();

        if (op.Option == "--extract")
            return ExtractBasic(block, names, name);

        var old = op.Values[0];

        if (!locals.TryGetValue(old, out var local))
            return new Result<List<TextChange>>.Failure($"Expected one unambiguous local '{old}'.");

        var changes = new List<TextChange> { new(local.Span, name) };

        foreach (var id in block.Statements
            .SelectMany(s => s
                .DescendantNodes()
                .OfType<VB.IdentifierNameSyntax>())
            .Where(i => i.Identifier.ValueText.Equals(old, StringComparison.OrdinalIgnoreCase)))
        {
            var reference = new TextChange(id.Span, name);
            changes.Add(reference);
        }

        return new Result<List<TextChange>>.Success(changes);
    }

    private Result<Dictionary<string, SyntaxToken>> ResolveBasicLocals(
        VB.MethodBlockSyntax block,
        List<string> names,
        string name)
    {
        var available = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

        if (!V.SyntaxFacts.IsValidIdentifier(name) || V.SyntaxFacts.GetKeywordKind(name) != V.SyntaxKind.None || available.Contains(name))
            return new Result<Dictionary<string, SyntaxToken>>.Failure("Choose an unused identifier.");

        var locals = new Dictionary<string, SyntaxToken>(StringComparer.OrdinalIgnoreCase);

        foreach (var statement in block.Statements)
        {
            var invalid = statement
                .DescendantNodes()
                .Any(n => n is VB.InvocationExpressionSyntax or VB.NameOfExpressionSyntax
                || n is VB.IdentifierNameSyntax id && !available.Contains(id.Identifier.ValueText));

            if (invalid || statement is not (VB.LocalDeclarationStatementSyntax or VB.ReturnStatementSyntax))
                return new Result<Dictionary<string, SyntaxToken>>.Failure("Expected arithmetic on parameters and earlier locals.");

            foreach (var variable in statement
                .DescendantNodes()
                .OfType<VB.ModifiedIdentifierSyntax>())
            {
                var key = variable.Identifier.ValueText;

                if (!available.Add(key) || key.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return new Result<Dictionary<string, SyntaxToken>>.Failure("Conflicting local names.");

                locals.Add(key, variable.Identifier);
            }
        }

        return new Result<Dictionary<string, SyntaxToken>>.Success(locals);
    }

    private Result<List<TextChange>> ExtractBasic(VB.MethodBlockSyntax block, List<string> names, string name)
    {
        var declaration = block.SubOrFunctionStatement;

        if (block.Statements.LastOrDefault() is not VB.ReturnStatementSyntax || declaration.AsClause == null
            || source.Root
                .DescendantTokens()
                .Any(t => t.ValueText.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return new Result<List<TextChange>>.Failure("Expected a returning function and unused name.");

        var indent = source.Indent(block.SpanStart);
        var modifier = block.Parent is VB.ModuleBlockSyntax ? "Private" : "Private Shared";
        var start = source.Line(declaration.Span.End).EndIncludingLineBreak;
        var end = source.Line(block.EndBlockStatement.SpanStart).Start;
        var helper = $"{indent}{modifier} Function {name}{declaration.ParameterList} {declaration.AsClause}{source.Newline}"
            + source.Text[start..end] + indent + "End Function";
        var call = $"{indent}    Return {name}({string.Join(", ", names)}){source.Newline}";
        var span = TextSpan.FromBounds(start, end);
        var invocation = new TextChange(span, call);
        var insertion = new TextSpan(source.Line(block.Span.End).End, 0);
        var extracted = new TextChange(insertion, source.Newline + source.Newline + helper);

        return new Result<List<TextChange>>.Success([invocation, extracted]);
    }
}
