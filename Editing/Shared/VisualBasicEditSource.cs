using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using V = Microsoft.CodeAnalysis.VisualBasic;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Editing;

public class VisualBasicEditSource(string path, string text) : EditSource(path, text)
{
    public override bool Basic => true;
    public override string DocumentationMarker => "'''";

    protected override SyntaxNode ParseRoot()
    {
        var options = new V.VisualBasicParseOptions(documentationMode: DocumentationMode.Diagnose);
        var tree = V.VisualBasicSyntaxTree.ParseText(Source, options, Path);

        return tree.GetRoot();
    }

    protected override SyntaxToken ParseToken(string text) => V.SyntaxFactory.ParseToken(text);

    public override bool IsComment(SyntaxTrivia trivia)
    {
        return (V.SyntaxKind)trivia.RawKind is V.SyntaxKind.CommentTrivia or V.SyntaxKind.DocumentationCommentTrivia;
    }

    public override VB.ClassBlockSyntax? SingleClass()
    {
        var classes = Root
            .DescendantNodes()
            .OfType<VB.ClassBlockSyntax>()
            .Take(2)
            .ToList();

        if (classes is not [var type])
            return null;

        var partial = type.ClassStatement.Modifiers.Any(t => t.ValueText.Equals("Partial", StringComparison.OrdinalIgnoreCase));
        var inherits = type.Implements.Count != 0 || type.Inherits.Count != 0;
        var hasInterface = Root
            .DescendantNodes()
            .OfType<VB.InterfaceBlockSyntax>()
            .Any();
        var hasColon = type
            .DescendantTrivia()
            .Any(t => t.RawKind == (int)V.SyntaxKind.ColonTrivia);

        return partial || inherits || hasInterface || hasColon ? null : type;
    }

    protected override List<MethodTarget> ReadMethods()
    {
        var methods = new List<MethodTarget>();

        foreach (var method in Root
            .DescendantNodes()
            .OfType<VB.MethodStatementSyntax>())
        {
            var block = method.Parent as VB.MethodBlockSyntax;
            var owner = method
                .Ancestors()
                .OfType<VB.TypeBlockSyntax>()
                .FirstOrDefault();
            var parameters = method.ParameterList?.Parameters.Select(p =>
            {
                var modifier = p.Modifiers.Any(t => t.RawKind == (int)V.SyntaxKind.ByRefKeyword) ? "ByRef " : "";

                return $"{modifier}{p.AsClause?.Type}{p.Identifier.ArrayRankSpecifiers}";
            });
            methods.Add(new MethodTarget
            {
                Node = block == null ? method : block,
                Name = method.Identifier.ValueText,
                Owner = owner?.BlockStatement.Identifier.ValueText ?? "",
                Parameters = string.Join(", ", parameters ?? []),
                Body = block == null ? null : TextSpan.FromBounds(method.Span.End, block.EndBlockStatement.SpanStart)
            });
        }

        return methods;
    }

    public override Result<MemberDeclaration> ParseMethod(string value)
    {
        if (MultilineData(value))
            return new Result<MemberDeclaration>.Failure("Use --replace for multiline data.");

        var tree = V.VisualBasicSyntaxTree.ParseText($"Class Container\n{value}\nEnd Class");
        var classes = tree
            .GetRoot()
            .DescendantNodes()
            .OfType<VB.ClassBlockSyntax>()
            .ToList();

        if (tree
            .GetDiagnostics()
            .Any(d => d.Severity == DiagnosticSeverity.Error) || classes.Count != 1
            || classes[0].Members.Count != 1 || classes[0].Members[0] is not VB.MethodBlockSyntax method)
            return new Result<MemberDeclaration>.Failure("Expected one complete VB method.");

        return Declaration(method.SubOrFunctionStatement.Identifier.ValueText, value);
    }

    public override Result<MemberDeclaration> ParseProperty(string value)
    {
        if (value.IndexOfAny(['\n', '\r']) >= 0)
            return new Result<MemberDeclaration>.Failure("Expected a single line property declaration.");

        var parts = value.Split('=', 2);
        var declaration = parts[0].Trim();
        var words = Regex.Split(declaration, @"\s+");
        var basic = words.Length == 3 && words[1].Equals("As", StringComparison.OrdinalIgnoreCase);

        if (words.Length != 2 && !basic)
            return new Result<MemberDeclaration>.Failure("Expected a property name and type.");

        var name = words[basic ? 0 : 1];
        var type = basic ? words[2] : words[0].ToLowerInvariant() switch
        {
            "int" => "Integer",
            "bool" => "Boolean",
            "string" => "String",
            "object" => "Object",
            "long" => "Long",
            "decimal" => "Decimal",
            "double" => "Double",
            "float" => "Single",
            "short" => "Short",
            "byte" => "Byte",
            _ => words[0]
        };
        var valueText = parts.Length == 2 ? parts[1].Trim() : null;

        if (valueText != null && !Regex.IsMatch(valueText, @"^(?:""(?:""""|[^""])*""|-?[0-9]+|True|False|Nothing|String\.Empty|New Object\(\))$", RegexOptions.IgnoreCase))
            return new Result<MemberDeclaration>.Failure("Unsupported property initializer.");

        var initializer = valueText == null ? "" : " = " + valueText;
        var property = $"Public Property {name} As {type}{initializer}";
        var parsed = V.VisualBasicSyntaxTree.ParseText($"Class Container\n{property}\nEnd Class");

        if (!V.SyntaxFacts.IsValidIdentifier(name) || parsed
            .GetDiagnostics()
            .Any(d => d.Severity == DiagnosticSeverity.Error))
            return new Result<MemberDeclaration>.Failure("Invalid VB property.");

        return Declaration(name, property);
    }

    public override Result<List<TextChange>> InsertDependency(string dependency, string? position)
    {
        var type = SingleClass();

        if (type == null)
            return new Result<List<TextChange>>.Failure("Expected one nonpartial class.");

        var parameterName = DependencyName(type, dependency);

        if (parameterName is not Result<string>.Success { Value: var name })
            return parameterName.PropagateFailure<List<TextChange>>();

        var indent = MemberIndent(type.EndClassStatement.SpanStart, type.Members);
        var nl = Newline;
        var inner = indent + (indent.Contains('\t') ? "\t" : "    ");
        var constructors = type.Members
            .OfType<VB.ConstructorBlockSyntax>()
            .ToList();
        var constructor = constructors.FirstOrDefault();

        if (position != null || constructors.Count > 1 || constructor != null && Regex.IsMatch(constructor.ToString(),
            @"\b(Shared|Optional|ParamArray|MyBase\.New|Me\.New)\b", RegexOptions.IgnoreCase))
            return new Result<List<TextChange>>.Failure("Expected one simple VB constructor.");

        var field = $"{indent}Private ReadOnly _{name} As {dependency}{nl}";
        var assignment = $"{inner}Me._{name} = {name}{nl}";
        var parameter = $"{name} As {dependency}";
        var point = Line(type.ClassStatement.Span.End).EndIncludingLineBreak;

        if (constructor == null)
        {
            var inserted = new TextChange(new TextSpan(point, 0), $"{field}{nl}{indent}Public Sub New({parameter}){nl}{assignment}{indent}End Sub{nl}");

            return new Result<List<TextChange>>.Success([inserted]);
        }

        var statement = constructor.SubNewStatement;
        var parameters = statement.ParameterList;

        if (parameters == null)
            return new Result<List<TextChange>>.Failure("Expected constructor parentheses.");

        var declaration = new TextChange(new TextSpan(point, 0), field);
        var positionInList = new TextSpan(parameters.CloseParenToken.SpanStart, 0);
        var argument = new TextChange(positionInList, parameters.Parameters.Count > 0 ? ", " + parameter : parameter);
        var endOfLine = Line(statement.Span.End).EndIncludingLineBreak;
        var initialization = new TextChange(new TextSpan(endOfLine, 0), assignment);

        return new Result<List<TextChange>>.Success([declaration, argument, initialization]);
    }

    public Result<List<TextChange>> RenameLocal(VB.MethodBlockSyntax block, string old, string name)
    {
        var names = ParameterNames(block);
        var resolved = ResolveLocals(block, names, name);

        if (resolved is not Result<Dictionary<string, SyntaxToken>>.Success { Value: var locals })
            return resolved.PropagateFailure<List<TextChange>>();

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

    private IReadOnlyList<string> ParameterNames(VB.MethodBlockSyntax block)
    {
        return block.SubOrFunctionStatement.ParameterList?.Parameters
            .Select(p => p.Identifier.Identifier.ValueText)
            .ToArray() ?? Array.Empty<string>();
    }

    private Result<Dictionary<string, SyntaxToken>> ResolveLocals(
        VB.MethodBlockSyntax block,
        IEnumerable<string> names,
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

    public Result<List<TextChange>> ExtractCalculation(VB.MethodBlockSyntax block, string name)
    {
        var names = ParameterNames(block);
        var resolved = ResolveLocals(block, names, name);

        if (resolved is not Result<Dictionary<string, SyntaxToken>>.Success)
            return resolved.PropagateFailure<List<TextChange>>();

        var declaration = block.SubOrFunctionStatement;

        if (block.Statements.LastOrDefault() is not VB.ReturnStatementSyntax || declaration.AsClause == null
            || Root
                .DescendantTokens()
                .Any(t => t.ValueText.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return new Result<List<TextChange>>.Failure("Expected a returning function and unused name.");

        var indent = Indent(block.SpanStart);
        var modifier = block.Parent is VB.ModuleBlockSyntax ? "Private" : "Private Shared";
        var start = Line(declaration.Span.End).EndIncludingLineBreak;
        var end = Line(block.EndBlockStatement.SpanStart).Start;
        var helper = $"{indent}{modifier} Function {name}{declaration.ParameterList} {declaration.AsClause}{Newline}"
            + Text[start..end] + indent + "End Function";
        var call = $"{indent}    Return {name}({string.Join(", ", names)}){Newline}";
        var span = TextSpan.FromBounds(start, end);
        var invocation = new TextChange(span, call);
        var insertion = new TextSpan(Line(block.Span.End).End, 0);
        var extracted = new TextChange(insertion, Newline + Newline + helper);

        return new Result<List<TextChange>>.Success([invocation, extracted]);
    }
}
