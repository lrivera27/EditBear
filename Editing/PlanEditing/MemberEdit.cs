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
    private readonly HashSet<string> proposed = new(source.Basic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly List<string> declarations = [];

    public string? Plan(EditOperation operation)
    {
        if (source.Directives.Count != 0 || source.SyntaxError != null)
        {
            return "Expected valid syntax without preprocessor directives.";
        }

        var types = source.Root.DescendantNodes().Where(n => n is ClassDeclarationSyntax or VB.ClassBlockSyntax).ToList();
        if (types.Count != 1 || !Supported(types[0]))
        {
            return "Expected one nonpartial class.";
        }

        var type = types[0];
        var closing = type is ClassDeclarationSyntax cs ? cs.CloseBraceToken.SpanStart : ((VB.ClassBlockSyntax)type).EndClassStatement.SpanStart;
        var members = type is VB.ClassBlockSyntax vb ? vb.Members.Cast<SyntaxNode>().ToList() : ((ClassDeclarationSyntax)type).Members.Cast<SyntaxNode>().ToList();
        var outer = source.Indent(closing);
        var indent = members.Select(m => source.Indent(m.SpanStart)).FirstOrDefault(i => i.Length > outer.Length)
            ?? outer + (outer.Contains('\t') ? "\t" : "    ");
        if (operation.Option is "--inject" or "--add-dependency")
        {
            return new DependencyEdit(source, indent).Plan(type, operation.Values);
        }

        var method = operation.Option == "--add-method";
        foreach (var value in operation.Values)
        {
            var error = method ? AddMethod(value) : AddProperty(value);
            if (error != null)
            {
                return error;
            }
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
        source.Changes.Add(new TextChange(span, prefix + added + source.Newline + suffix));
        return null;
    }

    private bool Supported(SyntaxNode type)
    {
        if (type is ClassDeclarationSyntax cs)
        {
            return !cs.Modifiers.Any(SyntaxKind.PartialKeyword);
        }

        var vb = (VB.ClassBlockSyntax)type;
        return !vb.ClassStatement.Modifiers.Any(t => t.ValueText.Equals("Partial", StringComparison.OrdinalIgnoreCase))
            && !source.Root.DescendantNodes().OfType<VB.InterfaceBlockSyntax>().Any()
            && vb.Implements.Count == 0 && vb.Inherits.Count == 0
            && !vb.DescendantTrivia().Any(t => t.RawKind == (int)V.SyntaxKind.ColonTrivia);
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
        {
            return false;
        }

        var previous = source.Line(members[^2].Span.End);
        var end = source.Line(members[^1].SpanStart);
        return previous.LineNumber + 1 < end.LineNumber
            && string.IsNullOrWhiteSpace(source.Source.Lines[previous.LineNumber + 1].ToString());
    }

    private string? AddMethod(string value)
    {
        if (source.MultilineData(value))
        {
            return "Use --replace for multiline data.";
        }

        if (!source.Basic)
        {
            return CSharpMethod(value);
        }

        var tree = V.VisualBasicSyntaxTree.ParseText($"Class Container\n{value}\nEnd Class");
        var classes = tree.GetRoot().DescendantNodes().OfType<VB.ClassBlockSyntax>().ToList();
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error) || classes.Count != 1
            || classes[0].Members.Count != 1 || classes[0].Members[0] is not VB.MethodBlockSyntax method)
        {
            return "Expected one complete VB method.";
        }

        return Add(method.SubOrFunctionStatement.Identifier.ValueText, value);
    }

    private string? CSharpMethod(string value)
    {
        var member = SyntaxFactory.ParseMemberDeclaration(value);
        if (member is not MethodDeclarationSyntax declaration || member.ContainsDiagnostics || member.ContainsDirectives
            || declaration.Body == null && declaration.ExpressionBody == null)
        {
            return "Expected one complete C# method.";
        }

        return Add(declaration.Identifier.ValueText, value);
    }

    private string? AddProperty(string value)
    {
        if (value.IndexOfAny(['\n', '\r']) >= 0)
        {
            return "Expected a single line property declaration.";
        }

        if (source.Basic)
        {
            return BasicProperty(value);
        }

        var member = SyntaxFactory.ParseMemberDeclaration(value + ";");
        if (member is not FieldDeclarationSyntax field || field.ContainsDiagnostics || field.Modifiers.Count != 0
            || field.AttributeLists.Count != 0 || field.Declaration.Variables.Count != 1)
        {
            return "Expected a type and property name with optional initializer.";
        }

        var variable = field.Declaration.Variables[0];
        var initializer = variable.Initializer == null ? "" : $" = {variable.Initializer.Value};";
        var property = $"public {field.Declaration.Type} {variable.Identifier} {{ get; set; }}{initializer}";
        return Add(variable.Identifier.ValueText, property);
    }

    private string? BasicProperty(string value)
    {
        var parts = value.Split('=', 2);
        var words = Regex.Split(parts[0].Trim(), @"\s+");
        var basic = words.Length == 3 && words[1].Equals("As", StringComparison.OrdinalIgnoreCase);
        if (words.Length != 2 && !basic)
        {
            return "Expected a property name and type.";
        }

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
        {
            return "Unsupported property initializer.";
        }

        var initializer = valueText == null ? "" : " = " + valueText;
        var property = $"Public Property {name} As {type}{initializer}";
        var parsed = V.VisualBasicSyntaxTree.ParseText($"Class Container\n{property}\nEnd Class");
        if (!V.SyntaxFacts.IsValidIdentifier(name) || parsed.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            return "Invalid VB property.";
        }

        return Add(name, property);
    }

    private string? Add(string name, string declaration)
    {
        var comparison = source.Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var accessor = source.Basic && (name.StartsWith("get_", comparison) || name.StartsWith("set_", comparison));
        var used = source.Root.DescendantTokens().Any(t =>
        {
            if (t.Parent is VB.ModifiedIdentifierSyntax { Parent: VB.ParameterSyntax } or ParameterSyntax)
            {
                return false;
            }

            return t.ValueText.Equals(name, comparison) || accessor && t.ValueText.Equals(name[4..], comparison);
        });
        if (used || !proposed.Add(name))
        {
            return $"'{name}' is already used. Add a method before inserting calls to it.";
        }

        declarations.Add(declaration);
        return null;
    }
}
