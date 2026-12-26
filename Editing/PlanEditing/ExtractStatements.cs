using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class ExtractStatements(EditSource source, SemanticModel model)
{
    public Result<List<TextChange>> Plan(MethodDeclarationSyntax method, string lines, string name)
    {
        var ends = lines.Split('-');

        if (ends.Length != 2 || !int.TryParse(ends[0], out var start) || !int.TryParse(ends[1], out var end)
            || method.Body == null || start <= 0 || end < start || end > source.Source.Lines.Count)
            return new Result<List<TextChange>>.Failure("Choose a valid line range.");

        var span = TextSpan.FromBounds(source.Source.Lines[start - 1].Start, source.Source.Lines[end - 1].End);
        var selected = method.Body.Statements
            .Where(s => span.Contains(s.Span))
            .ToList();

        if (!CompleteStatements(selected, start, end))
            return new Result<List<TextChange>>.Failure("Choose complete sibling statements.");

        var nodes = selected
            .SelectMany(s => s.DescendantNodesAndSelf())
            .ToList();

        if (nodes.Any(n => n is InvocationExpressionSyntax or YieldStatementSyntax or AwaitExpressionSyntax
            or GotoStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax
            || n is ReturnStatementSyntax && n != selected[^1]))
            return new Result<List<TextChange>>.Failure("Cannot move calls or escaping control flow.");

        var flow = model.AnalyzeDataFlow(selected[0], selected[^1]);
        var returns = selected[^1] is ReturnStatementSyntax;

        if (flow == null || !flow.Succeeded || flow.DataFlowsOut.Length > (returns ? 0 : 1) || flow.Captured.Any())
            return new Result<List<TextChange>>.Failure("Expected at most one output.");

        var output = flow.DataFlowsOut.FirstOrDefault();
        var parameters = flow.DataFlowsIn
            .Where(s => s is ILocalSymbol or IParameterSymbol)
            .OrderBy(s => s.Locations[0].SourceSpan.Start)
            .ToList();
        var declarations = parameters.Select(p => $"{TypeName(p)} {p.Name}");
        var arguments = parameters.Select(p => p.Name);
        var result = returns ? method.ReturnType.ToString() : output == null ? "void" : TypeName(output);
        var variable = flow.VariablesDeclared.Any(s => SymbolEqualityComparer.Default.Equals(s, output)) ? "var " : "";
        var prefix = returns ? "return " : output == null ? "" : $"{variable}{output.Name} = ";
        var indent = source.Indent(method.SpanStart);
        var inner = source.Indent(selected[0].SpanStart);
        var nl = source.Newline;
        var modifier = flow.DataFlowsIn.Any(s => s.Name == "this") ? "" : "static ";
        var tail = output == null ? "" : $"{inner}return {output.Name};{nl}";
        var helper = $"{nl}{nl}{indent}private {modifier}{result} {name}({string.Join(", ", declarations)}){nl}{indent}{{{nl}"
            + source.Text[span.Start..span.End] + nl + tail + indent + "}";
        var call = $"{inner}{prefix}{name}({string.Join(", ", arguments)});";
        var invocation = new TextChange(span, call);
        var insertion = new TextSpan(source.Line(method.Span.End).End, 0);
        var declaration = new TextChange(insertion, helper);

        return new Result<List<TextChange>>.Success([invocation, declaration]);
    }

    private bool CompleteStatements(List<StatementSyntax> selected, int start, int end)
    {
        if (selected.Count == 0)
            return false;

        var first = selected[0]
            .GetLocation()
            .GetLineSpan().StartLinePosition.Line;
        var last = selected[^1]
            .GetLocation()
            .GetLineSpan().EndLinePosition.Line;

        return first == start - 1 && last == end - 1;
    }

    private string TypeName(ISymbol symbol)
    {
        var type = symbol is ILocalSymbol local ? local.Type : (symbol as IParameterSymbol)?.Type;

        return type?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) ?? "";
    }
}
