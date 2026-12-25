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

    public string? Plan(MethodTarget method, EditOperation op)
    {
        if (method.Node is VB.MethodBlockSyntax block)
        {
            return Basic(block, op);
        }

        if (method.Node is not MethodDeclarationSyntax declaration)
        {
            return "Expected a method declaration.";
        }

        var name = op.Values[^1];
        if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
        {
            return "Expected a valid C# identifier.";
        }

        model ??= bindings.Bind(source);
        if (model == null)
        {
            return "Cannot bind local with conditional compilation.";
        }

        var error = model.GetDiagnostics(declaration.Span).FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null)
        {
            return $"compiler errors in {method.Name}: {error}";
        }

        if (op.Option == "--rename")
        {
            return Rename(declaration, model, op.Values[0], name);
        }

        if (source.Root.DescendantTokens().Any(t => t.ValueText == name))
        {
            return "Choose an unused method name.";
        }

        return op.Option == "--extract-lines"
            ? new ExtractStatements(source, model).Plan(declaration, op.Values[0], name)
            : Extract(declaration, name);
    }

    private string? Rename(MethodDeclarationSyntax method, SemanticModel semantic, string old, string name)
    {
        if (method.DescendantTokens().Any(t => t.ValueText == name))
        {
            return $"Choose an unused local name instead of '{name}'.";
        }

        var declarations = method.DescendantNodes()
            .Where(n => n is VariableDeclaratorSyntax or ForEachStatementSyntax or SingleVariableDesignationSyntax or CatchDeclarationSyntax)
            .Select(n => semantic.GetDeclaredSymbol(n)).OfType<ILocalSymbol>().Where(s => s.Name == old).ToList();
        if (declarations.Count != 1)
        {
            return $"Expected one unambiguous local '{old}'.";
        }

        var local = declarations[0];
        source.Changes.Add(new TextChange(local.Locations[0].SourceSpan, name));
        foreach (var id in method.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i => i.Identifier.ValueText == old))
        {
            var symbol = semantic.GetSymbolInfo(id).Symbol;
            if (!SymbolEqualityComparer.Default.Equals(local, symbol))
            {
                continue;
            }

            if (id.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression.ToString() == "nameof"))
            {
                return "Cannot safely change nameof.";
            }

            if (id.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
                || id.Parent is ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax })
            {
                return "Cannot safely change an inferred name.";
            }

            source.Changes.Add(new TextChange(id.Span, name));
        }

        return null;
    }

    private string? Extract(MethodDeclarationSyntax method, string name)
    {
        var parameters = method.ParameterList.Parameters;
        var expression = method.ExpressionBody?.Expression;
        if (method.Body?.Statements.Count == 1 && method.Body.Statements[0] is ReturnStatementSyntax statement)
        {
            expression = statement.Expression;
        }

        if (expression == null || parameters.Any(p => p.Modifiers.Count != 0))
        {
            return "Expected a simple calculation.";
        }

        var arguments = parameters.Select(p => p.Identifier.Text).ToList();
        foreach (var node in expression.DescendantNodesAndSelf())
        {
            if (node is IdentifierNameSyntax identifier && arguments.Contains(identifier.Identifier.Text))
            {
                continue;
            }

            if (node is LiteralExpressionSyntax or ParenthesizedExpressionSyntax or BinaryExpressionSyntax
                && !node.IsKind(SyntaxKind.IsExpression) && !node.IsKind(SyntaxKind.AsExpression))
            {
                continue;
            }

            return "Expected simple arithmetic on parameters.";
        }

        var call = $"{name}({string.Join(", ", arguments)})";
        var before = source.Text[expression.SpanStart - 1];
        var prefix = char.IsLetterOrDigit(before) ? " " : "";
        source.Changes.Add(new TextChange(expression.Span, prefix + call));
        var indent = source.Indent(method.SpanStart);
        var line = source.Line(method.Span.End);
        var helper = $"{indent}private static {method.ReturnType} {name}{method.ParameterList} => {expression};";
        var start = Math.Min(line.End, method.FullSpan.End);
        source.Changes.Add(new TextChange(new TextSpan(start, 0), source.Newline + source.Newline + helper + (start < line.End ? source.Newline : "")));
        return null;
    }

    private string? Basic(VB.MethodBlockSyntax block, EditOperation op)
    {
        if (op.Pattern || op.Option == "--extract-lines")
        {
            return "This operation requires C#.";
        }

        var name = op.Values[^1];
        var declaration = block.SubOrFunctionStatement;
        var names = declaration.ParameterList?.Parameters.Select(p => p.Identifier.Identifier.ValueText).ToList() ?? [];
        var available = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        if (!V.SyntaxFacts.IsValidIdentifier(name) || V.SyntaxFacts.GetKeywordKind(name) != V.SyntaxKind.None || available.Contains(name))
        {
            return "Choose an unused identifier.";
        }

        var locals = new Dictionary<string, SyntaxToken>(StringComparer.OrdinalIgnoreCase);
        foreach (var statement in block.Statements)
        {
            var invalid = statement.DescendantNodes().Any(n => n is VB.InvocationExpressionSyntax or VB.NameOfExpressionSyntax
                || n is VB.IdentifierNameSyntax id && !available.Contains(id.Identifier.ValueText));
            if (invalid || statement is not (VB.LocalDeclarationStatementSyntax or VB.ReturnStatementSyntax))
            {
                return "Expected arithmetic on parameters and earlier locals.";
            }

            foreach (var variable in statement.DescendantNodes().OfType<VB.ModifiedIdentifierSyntax>())
            {
                var key = variable.Identifier.ValueText;
                if (!available.Add(key) || key.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return "Conflicting local names.";
                }

                locals.Add(key, variable.Identifier);
            }
        }

        if (op.Option == "--extract")
        {
            return ExtractBasic(block, names, name);
        }

        var old = op.Values[0];
        if (!locals.TryGetValue(old, out var local))
        {
            return $"Expected one unambiguous local '{old}'.";
        }

        source.Changes.Add(new TextChange(local.Span, name));
        foreach (var id in block.Statements.SelectMany(s => s.DescendantNodes().OfType<VB.IdentifierNameSyntax>())
            .Where(i => i.Identifier.ValueText.Equals(old, StringComparison.OrdinalIgnoreCase)))
        {
            source.Changes.Add(new TextChange(id.Span, name));
        }

        return null;
    }

    private string? ExtractBasic(VB.MethodBlockSyntax block, List<string> names, string name)
    {
        var declaration = block.SubOrFunctionStatement;
        if (block.Statements.LastOrDefault() is not VB.ReturnStatementSyntax || declaration.AsClause == null
            || source.Root.DescendantTokens().Any(t => t.ValueText.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            return "Expected a returning function and unused name.";
        }

        var indent = source.Indent(block.SpanStart);
        var modifier = block.Parent is VB.ModuleBlockSyntax ? "Private" : "Private Shared";
        var start = source.Line(declaration.Span.End).EndIncludingLineBreak;
        var end = source.Line(block.EndBlockStatement.SpanStart).Start;
        var helper = $"{indent}{modifier} Function {name}{declaration.ParameterList} {declaration.AsClause}{source.Newline}"
            + source.Text[start..end] + indent + "End Function";
        var call = $"{indent}    Return {name}({string.Join(", ", names)}){source.Newline}";
        source.Changes.Add(new TextChange(TextSpan.FromBounds(start, end), call));
        source.Changes.Add(new TextChange(new TextSpan(source.Line(block.Span.End).End, 0), source.Newline + source.Newline + helper));
        return null;
    }
}
