using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System.Text.RegularExpressions;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;
using V = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Editing;

public class DependencyEdit(EditSource source, string indent)
{
    private readonly string nl = source.Newline;
    private readonly string inner = indent + (indent.Contains('\t') ? "\t" : "    ");

    public Result<List<TextChange>> Plan(SyntaxNode type, string dependency, string? position)
    {
        if (!Regex.IsMatch(dependency, @"^[A-Za-z_]\w*$"))
            return new Result<List<TextChange>>.Failure("Choose a simple dependency type.");

        var stem = dependency.Length > 1 && dependency[0] == 'I' && char.IsUpper(dependency[1]) ? dependency[1..] : dependency;
        var name = char.ToLowerInvariant(stem[0]) + stem[1..];
        var comparison = source.Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var conflict = type
            .DescendantTokens()
            .Any(t => t.ValueText.Equals(name, comparison) || t.ValueText.Equals("_" + name, comparison)
            || t.ValueText.Equals(dependency, comparison));

        if (conflict || source.Basic && V.SyntaxFacts.GetKeywordKind(name) != V.SyntaxKind.None
            || !source.Basic && SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
            return new Result<List<TextChange>>.Failure("Choose an unused dependency type and name.");

        return type switch
        {
            ClassDeclarationSyntax cs => CSharp(cs, dependency, name, position),
            VB.ClassBlockSyntax vb => Basic(vb, dependency, name, position),
            _ => new Result<List<TextChange>>.Failure("Expected one nonpartial class.")
        };
    }

    private Result<List<TextChange>> CSharp(ClassDeclarationSyntax type, string dependency, string name, string? position)
    {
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
        var line = source.Line(point);
        var inline = line.LineNumber == source.Line(type.CloseBraceToken.SpanStart).LineNumber
            || !string.IsNullOrWhiteSpace(source.Text[point..line.End]);
        var leading = inline ? nl : "";
        point = inline ? point : line.EndIncludingLineBreak;

        if (constructor?.Body == null)
        {
            var newConstructor = $"{indent}public {type.Identifier}({parameter}){nl}{indent}{{{nl}{inner}{assignment}{nl}{indent}}}{nl}";
            var inserted = Insert(point, leading + field + nl + newConstructor);

            return new Result<List<TextChange>>.Success([inserted]);
        }

        var changes = new List<TextChange> { Insert(point, leading + field) };
        var close = constructor.ParameterList.CloseParenToken.SpanStart;

        if (number > parameters.Count)
        {
            var appended = Insert(close, parameters.Count == 0 ? parameter : ", " + parameter);
            changes.Add(appended);
        }
        else
        {
            var target = parameters[number - 1].SpanStart;
            var separator = source.Line(target).LineNumber > source.Line(constructor.ParameterList.OpenParenToken.SpanStart).LineNumber
                ? nl + source.Indent(target) : " ";
            var inserted = Insert(target, parameter + "," + separator);
            changes.Add(inserted);
        }

        var start = constructor.Body.OpenBraceToken.Span.End;
        var opening = source.Line(start);
        var sameLine = opening.LineNumber == source.Line(constructor.Body.CloseBraceToken.SpanStart).LineNumber;
        var initialization = Insert(sameLine ? start : opening.EndIncludingLineBreak, sameLine ? " " + assignment + " " : inner + assignment + nl);
        changes.Add(initialization);
        var docs = Documentation(constructor, number, name);

        if (docs is not Result<List<TextChange>>.Success { Value: var comments })
            return docs;

        changes.AddRange(comments);

        return new Result<List<TextChange>>.Success(changes);
    }

    private Result<List<TextChange>> Documentation(ConstructorDeclarationSyntax constructor, int position, string name)
    {
        var leading = source.Text[constructor.FullSpan.Start..constructor.SpanStart];
        var lines = Regex.Matches(leading, @"(?m)^[ \t]*///\s*<param\s+name=""([^""]+)"".*$");

        if (lines.Count == 0)
            return new Result<List<TextChange>>.Success([]);

        var names = constructor.ParameterList.Parameters.Select(p => p.Identifier.ValueText);
        var documented = lines.Select(line => line.Groups[1].Value);

        if (!names.SequenceEqual(documented))
            return new Result<List<TextChange>>.Failure("Expected parameter documentation in declaration order.");

        var offset = position <= lines.Count ? lines[position - 1].Index : lines[^1].Index + lines[^1].Length + 1;
        var documentation = Insert(constructor.FullSpan.Start + offset, $"{indent}/// <param name=\"{name}\"></param>{nl}");

        return new Result<List<TextChange>>.Success([documentation]);
    }

    private Result<List<TextChange>> Basic(VB.ClassBlockSyntax type, string dependency, string name, string? position)
    {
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
        var point = source.Line(type.ClassStatement.Span.End).EndIncludingLineBreak;

        if (constructor == null)
        {
            var inserted = Insert(point, $"{field}{nl}{indent}Public Sub New({parameter}){nl}{assignment}{indent}End Sub{nl}");

            return new Result<List<TextChange>>.Success([inserted]);
        }

        var statement = constructor.SubNewStatement;
        var parameters = statement.ParameterList;

        if (parameters == null)
            return new Result<List<TextChange>>.Failure("Expected constructor parentheses.");

        var declaration = Insert(point, field);
        var argument = Insert(parameters.CloseParenToken.SpanStart, parameters.Parameters.Count > 0 ? ", " + parameter : parameter);
        var initialization = Insert(source.Line(statement.Span.End).EndIncludingLineBreak, assignment);

        return new Result<List<TextChange>>.Success([declaration, argument, initialization]);
    }

    private TextChange Insert(int point, string text)
    {
        var span = new TextSpan(point, 0);

        return new TextChange(span, text);
    }
}
