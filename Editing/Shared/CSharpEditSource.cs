using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class CSharpEditSource(string path, string text) : EditSource(path, text)
{
    public override bool Basic => false;
    public override string DocumentationMarker => "///";

    protected override SyntaxNode ParseRoot()
    {
        var fullPath = System.IO.Path.GetFullPath(Path);
        var options = new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose);
        var tree = CSharpSyntaxTree.ParseText(Source, options, fullPath);

        return tree.GetRoot();
    }

    protected override SyntaxToken ParseToken(string text) => SyntaxFactory.ParseToken(text);

    public override bool IsComment(SyntaxTrivia trivia)
    {
        return trivia.Kind() is SyntaxKind.MultiLineCommentTrivia or SyntaxKind.SingleLineCommentTrivia
            or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;
    }

    public override ClassDeclarationSyntax? SingleClass()
    {
        var classes = Root
            .DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Take(2)
            .ToList();

        return classes is [var type] && !type.Modifiers.Any(SyntaxKind.PartialKeyword) ? type : null;
    }

    protected override List<MethodTarget> ReadMethods()
    {
        var methods = new List<MethodTarget>();

        foreach (var method in Root
            .DescendantNodes()
            .OfType<MethodDeclarationSyntax>())
        {
            var parameters = method.ParameterList.Parameters.Select(p =>
            {
                var modifiers = p.Modifiers.Where(t => t.ValueText is "ref" or "out" or "in");
                var modifier = string.Join(" ", modifiers);

                return p.Type == null ? p.Identifier.Text : $"{modifier} {p.Type}".Trim();
            });
            var body = method.Body;
            methods.Add(new MethodTarget
            {
                Node = method,
                Name = method.Identifier.ValueText,
                Owner = (method.Parent as TypeDeclarationSyntax)?.Identifier.ValueText ?? "",
                Parameters = string.Join(", ", parameters),
                Expression = method.ExpressionBody != null,
                Body = body == null ? method.ExpressionBody?.Expression.Span : TextSpan.FromBounds(body.OpenBraceToken.Span.End, body.CloseBraceToken.SpanStart)
            });
        }

        return methods;
    }

    public override Result<MemberDeclaration> ParseMethod(string value)
    {
        if (MultilineData(value))
            return new Result<MemberDeclaration>.Failure("Use --replace for multiline data.");

        var member = SyntaxFactory.ParseMemberDeclaration(value);

        if (member is not MethodDeclarationSyntax declaration || member.ContainsDiagnostics || member.ContainsDirectives
            || declaration.Body == null && declaration.ExpressionBody == null)
            return new Result<MemberDeclaration>.Failure("Expected one complete C# method.");

        return Declaration(declaration.Identifier.ValueText, value);
    }

    public override Result<MemberDeclaration> ParseProperty(string value)
    {
        if (value.IndexOfAny(['\n', '\r']) >= 0)
            return new Result<MemberDeclaration>.Failure("Expected a single line property declaration.");

        var member = SyntaxFactory.ParseMemberDeclaration(value + ";");

        if (member is not FieldDeclarationSyntax field || field.ContainsDiagnostics || field.Modifiers.Count != 0
            || field.AttributeLists.Count != 0 || field.Declaration.Variables.Count != 1)
            return new Result<MemberDeclaration>.Failure("Expected a type and property name with optional initializer.");

        var variable = field.Declaration.Variables[0];
        var initializer = variable.Initializer == null ? "" : $" = {variable.Initializer.Value};";
        var property = $"public {field.Declaration.Type} {variable.Identifier} {{ get; set; }}{initializer}";

        return Declaration(variable.Identifier.ValueText, property);
    }

    public override Result<List<TextChange>> InsertDependency(string dependency, string? position)
    {
        var type = SingleClass();

        if (type == null)
            return new Result<List<TextChange>>.Failure("Expected one nonpartial class.");

        var parameterName = DependencyName(type, dependency);

        if (parameterName is not Result<string>.Success { Value: var name })
            return parameterName.PropagateFailure<List<TextChange>>();

        var indent = MemberIndent(type.CloseBraceToken.SpanStart, type.Members);
        var nl = Newline;
        var inner = indent + (indent.Contains('\t') ? "\t" : "    ");
        var constructors = type.Members
            .OfType<ConstructorDeclarationSyntax>()
            .ToList();
        var constructor = constructors.FirstOrDefault();

        if (type.ParameterList != null || constructors.Count > 1 || constructor != null && (constructor.Body == null
            || constructor.Modifiers.Any(SyntaxKind.StaticKeyword)
            || constructor.ParameterList.Parameters.Any(p => p.Default != null || p.Modifiers.Count != 0)))
            return new Result<List<TextChange>>.Failure("Expected at most one simple constructor.");

        var parameters = constructor?.ParameterList.Parameters ?? default;
        var number = parameters.Count + 1;

        if (position != null && (!int.TryParse(position, out number) || number <= 0 || number > parameters.Count + 1))
            return new Result<List<TextChange>>.Failure($"Expected --position from 1 through {parameters.Count + 1}.");

        var parameter = $"{dependency} {name}";
        var field = $"{indent}private readonly {dependency} _{name};{nl}";
        var assignment = $"_{name} = {name};";
        var point = type.OpenBraceToken.Span.End;
        var line = Line(point);
        var inline = line.LineNumber == Line(type.CloseBraceToken.SpanStart).LineNumber
            || !string.IsNullOrWhiteSpace(Text[point..line.End]);
        var leading = inline ? nl : "";
        point = inline ? point : line.EndIncludingLineBreak;

        if (constructor?.Body == null)
        {
            var newConstructor = $"{indent}public {type.Identifier}({parameter}){nl}{indent}{{{nl}{inner}{assignment}{nl}{indent}}}{nl}";
            var inserted = new TextChange(new TextSpan(point, 0), leading + field + nl + newConstructor);

            return new Result<List<TextChange>>.Success([inserted]);
        }

        var fieldChange = new TextChange(new TextSpan(point, 0), leading + field);
        var changes = new List<TextChange> { fieldChange };
        var close = constructor.ParameterList.CloseParenToken.SpanStart;

        if (number > parameters.Count)
        {
            var appended = new TextChange(new TextSpan(close, 0), parameters.Count == 0 ? parameter : ", " + parameter);
            changes.Add(appended);
        }
        else
        {
            var target = parameters[number - 1].SpanStart;
            var separator = Line(target).LineNumber > Line(constructor.ParameterList.OpenParenToken.SpanStart).LineNumber
                ? nl + Indent(target) : " ";
            var inserted = new TextChange(new TextSpan(target, 0), parameter + "," + separator);
            changes.Add(inserted);
        }

        var start = constructor.Body.OpenBraceToken.Span.End;
        var opening = Line(start);
        var sameLine = opening.LineNumber == Line(constructor.Body.CloseBraceToken.SpanStart).LineNumber;
        var insertion = new TextSpan(sameLine ? start : opening.EndIncludingLineBreak, 0);
        var initialization = new TextChange(insertion, sameLine ? " " + assignment + " " : inner + assignment + nl);
        changes.Add(initialization);
        var docs = ParameterDocumentation(constructor, indent, number, name);

        if (docs is not Result<TextChange[]>.Success { Value: var comments })
            return docs.PropagateFailure<List<TextChange>>();

        changes.AddRange(comments);

        return new Result<List<TextChange>>.Success(changes);
    }

    private Result<TextChange[]> ParameterDocumentation(
        ConstructorDeclarationSyntax constructor,
        string indent,
        int position,
        string name)
    {
        var nl = Newline;
        var leading = Text[constructor.FullSpan.Start..constructor.SpanStart];
        var lines = Regex.Matches(leading, @"(?m)^[ \t]*///\s*<param\s+name=""([^""]+)"".*$");

        if (lines.Count == 0)
            return new Result<TextChange[]>.Success([]);

        var names = constructor.ParameterList.Parameters.Select(p => p.Identifier.ValueText);
        var documented = lines.Select(line => line.Groups[1].Value);

        if (!names.SequenceEqual(documented))
            return new Result<TextChange[]>.Failure("Expected parameter documentation in declaration order.");

        var offset = position <= lines.Count ? lines[position - 1].Index : lines[^1].Index + lines[^1].Length + 1;
        var insertion = new TextSpan(constructor.FullSpan.Start + offset, 0);
        var documentation = new TextChange(insertion, $"{indent}/// <param name=\"{name}\"></param>{nl}");

        return new Result<TextChange[]>.Success([documentation]);
    }

    public Result<List<TextChange>> RenameLocal(
        MethodDeclarationSyntax method,
        SemanticModel semantic,
        string old,
        string name)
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

    public Result<List<TextChange>> ExtractCalculation(MethodDeclarationSyntax method, string name)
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
        var before = Text[expression.SpanStart - 1];
        var prefix = char.IsLetterOrDigit(before) ? " " : "";
        var invocation = new TextChange(expression.Span, prefix + call);
        var indent = Indent(method.SpanStart);
        var line = Line(method.Span.End);
        var helper = $"{indent}private static {method.ReturnType} {name}{method.ParameterList} => {expression};";
        var start = Math.Min(line.End, method.FullSpan.End);
        var insertion = new TextSpan(start, 0);
        var declaration = new TextChange(insertion, Newline + Newline + helper + (start < line.End ? Newline : ""));

        return new Result<List<TextChange>>.Success([invocation, declaration]);
    }

    public Result<List<TextChange>> ExtractStatements(
        MethodDeclarationSyntax method,
        SemanticModel model,
        int start,
        int end,
        string name)
    {
        if (method.Body == null || start <= 0 || end < start || end > Source.Lines.Count)
            return new Result<List<TextChange>>.Failure("Choose a valid line range.");

        var span = TextSpan.FromBounds(Source.Lines[start - 1].Start, Source.Lines[end - 1].End);
        var selected = method.Body.Statements
            .Where(s => span.Contains(s.Span))
            .ToList();

        if (!CoversLines(selected, start, end))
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
        var declarations = parameters.Select(p => $"{ParameterType(p)} {p.Name}");
        var arguments = parameters.Select(p => p.Name);
        var result = returns ? method.ReturnType.ToString() : output == null ? "void" : ParameterType(output);
        var variable = flow.VariablesDeclared.Any(s => SymbolEqualityComparer.Default.Equals(s, output)) ? "var " : "";
        var prefix = returns ? "return " : output == null ? "" : $"{variable}{output.Name} = ";
        var indent = Indent(method.SpanStart);
        var inner = Indent(selected[0].SpanStart);
        var nl = Newline;
        var modifier = flow.DataFlowsIn.Any(s => s.Name == "this") ? "" : "static ";
        var tail = output == null ? "" : $"{inner}return {output.Name};{nl}";
        var helper = $"{nl}{nl}{indent}private {modifier}{result} {name}({string.Join(", ", declarations)}){nl}{indent}{{{nl}"
            + Text[span.Start..span.End] + nl + tail + indent + "}";
        var call = $"{inner}{prefix}{name}({string.Join(", ", arguments)});";
        var invocation = new TextChange(span, call);
        var insertion = new TextSpan(Line(method.Span.End).End, 0);
        var declaration = new TextChange(insertion, helper);

        return new Result<List<TextChange>>.Success([invocation, declaration]);
    }

    private bool CoversLines(List<StatementSyntax> selected, int start, int end)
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

    private string ParameterType(ISymbol symbol)
    {
        var type = symbol is ILocalSymbol local ? local.Type : (symbol as IParameterSymbol)?.Type;

        return type?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) ?? "";
    }
}
