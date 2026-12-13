using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class BlockExtraction
{
    public static string Plan(RefactorProject project, SyntaxTree tree, SourceChange change)
    {
        var root = tree.GetCompilationUnitRoot();
        var lookup = CSharpMethod.Find(root, change.Scope);
        if (lookup.Node is not { } method)
        {
            return lookup.Error;
        }

        if (method.Body == null || method.Parent is not ClassDeclarationSyntax owner || method.TypeParameterList != null
            || method.Modifiers.Any(SyntaxKind.AsyncKeyword) || owner.Modifiers.Any(SyntaxKind.PartialKeyword)
            || !CSharpRefactor.IsUnusedName(root, change.Text))
        {
            return "Choose a block method and an unused helper name in a nonpartial class.";
        }

        var source = tree.GetText();
        var selected = SelectStatements(method.Body, source, change.Find);
        if (selected == null)
        {
            return "Select complete sibling statements by their one-based file lines, e.g. --extract-lines 8-14 Helper.";
        }

        var first = selected[0];
        var last = selected[^1];
        var model = project.Snapshot.GetSemanticModel(tree);
        if (model.GetDiagnostics(method.Span).Any(item => item.Severity == DiagnosticSeverity.Error))
        {
            return "Fix the method's compiler errors before extracting statements.";
        }

        var flow = model.AnalyzeDataFlow(first, last);
        var control = model.AnalyzeControlFlow(first, last);
        if (flow is not { Succeeded: true } || control is not { Succeeded: true } || control.EntryPoints.Length != 0
            || flow.CapturedInside.Length != 0 || flow.DataFlowsOut.Length > 1
            || selected.SelectMany(item => item.DescendantNodesAndSelf()).Any(node => Unsupported(node, model)))
        {
            return "Choose a synchronous block with at most one output and no escaping captures or jumps.";
        }

        var returns = last is ReturnStatementSyntax;
        if (control.ExitPoints.Any(point => point != last || !returns) || returns && flow.DataFlowsOut.Length != 0
            || last is ReturnStatementSyntax { Expression: null })
        {
            return "Review control flow. Only a final return can leave the selected statements.";
        }

        var output = flow.DataFlowsOut.FirstOrDefault();
        var inputs = HelperInputs(flow, output);
        var parameters = new List<string>();
        var arguments = new List<string>();
        foreach (var input in inputs)
        {
            var type = TypeName(input, model, first.SpanStart);
            if (type == null)
            {
                return "Cannot safely pass an input to the extracted helper.";
            }

            var name = Identifier(input);
            parameters.Add($"{type} {name}");
            arguments.Add(name);
        }

        var returnType = returns ? method.ReturnType.ToString() : "void";
        var call = $"{change.Text}({string.Join(", ", arguments)})";
        var replacement = returns ? $"return {call};" : call + ";";
        var extraReturn = string.Empty;
        if (output != null)
        {
            var type = TypeName(output, model, first.SpanStart);
            if (type == null)
            {
                return "Cannot safely transfer the output of the extracted helper.";
            }

            returnType = type;
            var declare = flow.VariablesDeclared.Contains(output, SymbolEqualityComparer.Default) ? "var " : string.Empty;
            var outputName = Identifier(output);
            replacement = $"{declare}{outputName} = {call};";
            extraReturn = $"return {outputName};";
        }

        var originalText = source.ToString();
        var newline = FileContent.GetLineBreak(originalText);
        var methodLine = source.Lines.GetLineFromPosition(method.SpanStart);
        var indent = SourceIndentation.Leading(methodLine);
        var bodyIndent = indent + SourceIndentation.Unit(indent);
        var span = TextSpan.FromBounds(first.SpanStart, last.Span.End);
        var lines = SelectedLines(source, span);
        if (extraReturn.Length > 0)
        {
            lines.Add(extraReturn);
        }

        var body = SourceIndentation.Apply(string.Join(newline, lines), bodyIndent, newline);
        var modifier = method.Modifiers.Any(SyntaxKind.StaticKeyword) ? "static " : string.Empty;
        var signature = $"private {modifier}{returnType} {change.Text}({string.Join(", ", parameters)})";
        var helper = $"{indent}{signature}{newline}{indent}{{{newline}{body}{newline}{indent}}}{newline}";
        var position = method.FullSpan.End;
        var gap = source.Lines.GetLineFromPosition(position).Start == position ? newline : newline + newline;
        var changes = new SourceChanges();
        changes.Add(tree, span, replacement);
        changes.Insert(tree, position, gap + helper);
        return project.Change(changes);
    }

    private static List<ISymbol> HelperInputs(DataFlowAnalysis flow, ISymbol? output)
    {
        var inputs = flow.DataFlowsIn.Where(item => item is not IParameterSymbol { IsThis: true }).ToList();

        // A conditional assignment must retain the caller's value on paths that skip it
        if (output != null && !flow.AlwaysAssigned.Contains(output, SymbolEqualityComparer.Default)
            && !inputs.Contains(output, SymbolEqualityComparer.Default))
        {
            inputs.Add(output);
        }

        return inputs;
    }

    private static List<string> SelectedLines(SourceText source, TextSpan span)
    {
        var firstLine = source.Lines.GetLineFromPosition(span.Start);
        var indent = SourceIndentation.Leading(firstLine);
        var lines = source.ToString(span).ReplaceLineEndings("\n").Split('\n').ToList();
        for (var index = 1; index < lines.Count; index++)
        {
            if (lines[index].StartsWith(indent, StringComparison.Ordinal))
            {
                lines[index] = lines[index][indent.Length..];
            }
        }

        return lines;
    }

    private static List<StatementSyntax>? SelectStatements(BlockSyntax body, SourceText source, string range)
    {
        if (range.Split('-') is not [var left, var right] || !int.TryParse(left, out var start)
            || !int.TryParse(right, out var end) || start < 1 || start > end || end > source.Lines.Count)
        {
            return null;
        }

        var span = TextSpan.FromBounds(source.Lines[start - 1].Start, source.Lines[end - 1].End);
        foreach (var block in body.DescendantNodesAndSelf().OfType<BlockSyntax>())
        {
            var selected = block.Statements.Where(item => span.Contains(item.Span)).ToList();
            if (selected.Count == 0)
            {
                continue;
            }

            if (IsWhitespace(source, span.Start, selected[0].SpanStart)
                && IsWhitespace(source, selected[^1].Span.End, span.End))
            {
                return selected;
            }
        }

        return null;
    }

    private static bool IsWhitespace(SourceText source, int start, int end)
    {
        var span = TextSpan.FromBounds(start, end);
        var gap = source.ToString(span);
        return string.IsNullOrWhiteSpace(gap);
    }

    private static bool Unsupported(SyntaxNode node, SemanticModel model)
    {
        // A call can still compile when extraction silently changes its caller information
        if (node is InvocationExpressionSyntax call && model.GetOperation(call) is IInvocationOperation operation)
        {
            return operation.Arguments.Any(argument => argument.IsImplicit && argument.Parameter != null
                && argument.Parameter.GetAttributes().Any(attribute => attribute.AttributeClass?.Name
                    is "CallerMemberNameAttribute" or "CallerFilePathAttribute" or "CallerLineNumberAttribute"));
        }

        return node is YieldStatementSyntax or AwaitExpressionSyntax or GotoStatementSyntax or LocalFunctionStatementSyntax
            or RefExpressionSyntax or LocalDeclarationStatementSyntax { UsingKeyword.RawKind: not 0 }
            || node is LiteralExpressionSyntax or InterpolatedStringExpressionSyntax && node.ToString().Contains('\n');
    }

    private static string Identifier(ISymbol symbol)
    {
        return SyntaxFacts.GetKeywordKind(symbol.Name) == SyntaxKind.None ? symbol.Name : "@" + symbol.Name;
    }

    private static string? TypeName(ISymbol symbol, SemanticModel model, int position)
    {
        var type = symbol switch
        {
            ILocalSymbol { RefKind: RefKind.None } local => local.Type,
            IParameterSymbol { RefKind: RefKind.None } parameter => parameter.Type,
            _ => null,
        };
        return type == null || type.IsAnonymousType || type.TypeKind == TypeKind.Error
            ? null
            : type.ToMinimalDisplayString(model, position);
    }
}
