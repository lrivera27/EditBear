using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System.Text.RegularExpressions;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;
using V = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Editing;

public class MemberEdit(EditSource source)
{
    public Result<List<TextChange>> Plan(EditOperation operation)
    {
        if (source.Directives.Count != 0 || source.SyntaxError != null)
            return new Result<List<TextChange>>.Failure("Expected valid syntax without preprocessor directives.");

        var types = source.Root
            .DescendantNodes()
            .Where(node => node is ClassDeclarationSyntax or VB.ClassBlockSyntax)
            .ToList();

        if (types is [ClassDeclarationSyntax cs] && !cs.Modifiers.Any(SyntaxKind.PartialKeyword))
            return Insert(operation, cs, cs.CloseBraceToken.SpanStart, [.. cs.Members]);

        if (types is [VB.ClassBlockSyntax vb] && Supported(vb))
            return Insert(operation, vb, vb.EndClassStatement.SpanStart, [.. vb.Members]);

        return new Result<List<TextChange>>.Failure("Expected one nonpartial class.");
    }

    private bool Supported(VB.ClassBlockSyntax vb)
    {
        return !vb.ClassStatement.Modifiers.Any(t => t.ValueText.Equals("Partial", StringComparison.OrdinalIgnoreCase))
            && !source.Root
                .DescendantNodes()
                .OfType<VB.InterfaceBlockSyntax>()
                .Any()
            && vb.Implements.Count == 0 && vb.Inherits.Count == 0
            && !vb
                .DescendantTrivia()
                .Any(t => t.RawKind == (int)V.SyntaxKind.ColonTrivia);
    }

    private Result<List<TextChange>> Insert(
        EditOperation operation,
        SyntaxNode type,
        int closing,
        List<SyntaxNode> members)
    {
        var outer = source.Indent(closing);
        var indent = members
            .Select(m => source.Indent(m.SpanStart))
            .FirstOrDefault(i => i.Length > outer.Length)
            ?? outer + (outer.Contains('\t') ? "\t" : "    ");

        if (operation.Option is "--inject" or "--add-dependency")
        {
            var dependency = new DependencyEdit(source, indent);

            return dependency.Plan(type, operation.Values[0], operation.Position);
        }

        var method = operation.Option == "--add-method";
        var proposed = new HashSet<string>(source.Basic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var declarations = new List<string>();

        foreach (var value in operation.Values)
        {
            var parsed = method ? ParseMethod(value) : ParseProperty(value);

            if (parsed is not Result<MemberDeclaration>.Success { Value: var declaration })
                return parsed.PropagateFailure<List<TextChange>>();

            var name = declaration.Name;

            if (InUse(name) || !proposed.Add(name))
                return new Result<List<TextChange>>.Failure($"'{name}' is already used. Add a method before inserting calls to it.");

            declarations.Add(declaration.Text);
        }

        var blocks = declarations.Select(d => source.Block(d, indent));
        var added = string.Join(source.Newline, blocks);
        var line = source.Line(closing);
        var inline = !string.IsNullOrWhiteSpace(source.Text[line.Start..closing]);
        var position = inline ? closing : line.Start;
        var point = SkipBlanks(position);
        var gap = inline || method && (point != position || HasGap(members));
        var prefix = gap ? source.Newline : "";
        var suffix = inline ? source.Indent(type.SpanStart) : "";
        var span = TextSpan.FromBounds(point, position);
        var change = new TextChange(span, prefix + added + source.Newline + suffix);

        return new Result<List<TextChange>>.Success([change]);
    }

    private int SkipBlanks(int start)
    {
        var line = source.Line(start).LineNumber;

        while (line > 0 && string.IsNullOrWhiteSpace(source.Source.Lines[line - 1].ToString()))
        {
            line--;
            start = source.Source.Lines[line].Start;
        }

        return start;
    }

    private bool HasGap(List<SyntaxNode> members)
    {
        if (members.Count < 2)
            return false;

        var previous = source.Line(members[^2].Span.End);
        var end = source.Line(members[^1].SpanStart);

        return previous.LineNumber + 1 < end.LineNumber
            && string.IsNullOrWhiteSpace(source.Source.Lines[previous.LineNumber + 1].ToString());
    }

    private Result<MemberDeclaration> ParseMethod(string value)
    {
        if (source.MultilineData(value))
            return new Result<MemberDeclaration>.Failure("Use --replace for multiline data.");

        if (!source.Basic)
            return CSharpMethod(value);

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

    private Result<MemberDeclaration> CSharpMethod(string value)
    {
        var member = SyntaxFactory.ParseMemberDeclaration(value);

        if (member is not MethodDeclarationSyntax declaration || member.ContainsDiagnostics || member.ContainsDirectives
            || declaration.Body == null && declaration.ExpressionBody == null)
            return new Result<MemberDeclaration>.Failure("Expected one complete C# method.");

        return Declaration(declaration.Identifier.ValueText, value);
    }

    private Result<MemberDeclaration> ParseProperty(string value)
    {
        if (value.IndexOfAny(['\n', '\r']) >= 0)
            return new Result<MemberDeclaration>.Failure("Expected a single line property declaration.");

        if (source.Basic)
            return BasicProperty(value);

        var member = SyntaxFactory.ParseMemberDeclaration(value + ";");

        if (member is not FieldDeclarationSyntax field || field.ContainsDiagnostics || field.Modifiers.Count != 0
            || field.AttributeLists.Count != 0 || field.Declaration.Variables.Count != 1)
            return new Result<MemberDeclaration>.Failure("Expected a type and property name with optional initializer.");

        var variable = field.Declaration.Variables[0];
        var initializer = variable.Initializer == null ? "" : $" = {variable.Initializer.Value};";
        var property = $"public {field.Declaration.Type} {variable.Identifier} {{ get; set; }}{initializer}";

        return Declaration(variable.Identifier.ValueText, property);
    }

    private Result<MemberDeclaration> BasicProperty(string value)
    {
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

    private Result<MemberDeclaration> Declaration(string name, string declaration)
    {
        var member = new MemberDeclaration { Name = name, Text = declaration };

        return new Result<MemberDeclaration>.Success(member);
    }

    private bool InUse(string name)
    {
        var comparison = source.Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var accessor = source.Basic && (name.StartsWith("get_", comparison) || name.StartsWith("set_", comparison));
        var used = source.Root
            .DescendantTokens()
            .Any(t =>
        {
            if (t.Parent is VB.ModifiedIdentifierSyntax { Parent: VB.ParameterSyntax } or ParameterSyntax)
                return false;

            return t.ValueText.Equals(name, comparison) || accessor && t.ValueText.Equals(name[4..], comparison);
        });

        return used;
    }
}
