using System.Text.RegularExpressions;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.EditSource;

internal static class VisualBasicSource
{
    private const string Unsupported = "Use one simple VB Class or Module with single-line declarations. Use exact edits for unsupported syntax.";

    internal static IEnumerable<SourceEditContent> Inspect(string source, List<string?> selectors)
    {
        var parsed = VisualBasicMethod.Parse(source);
        if (parsed.Node is not { } root)
        {
            yield return new SourceEditContent { Error = parsed.Error };
            yield break;
        }

        foreach (var name in selectors.DefaultIfEmpty())
        {
            yield return name == null ? Outline(root) : Inspect(root, name);
        }
    }

    private static SourceEditContent Outline(SyntaxNode root)
    {
        var types = root.DescendantNodes(node => node is CompilationUnitSyntax or NamespaceBlockSyntax or TypeBlockSyntax)
            .OfType<TypeBlockSyntax>()
            .Where(type => type is not InterfaceBlockSyntax);
        var lines = new List<string>();
        foreach (var type in types)
        {
            lines.Add(OutlineLine(type, type.BlockStatement));
            foreach (var member in type.Members)
            {
                SyntaxNode? header = member switch
                {
                    MethodBlockBaseSyntax method => method.BlockStatement,
                    PropertyBlockSyntax property => property.PropertyStatement,
                    FieldDeclarationSyntax or PropertyStatementSyntax or MethodStatementSyntax => member,
                    _ => null,
                };
                if (header != null)
                {
                    lines.Add(OutlineLine(member, header));
                }
            }
        }

        return lines.Count == 0
            ? new SourceEditContent { Error = "Choose a VB class, structure or module." }
            : new SourceEditContent { RemainingSource = string.Join('\n', lines) };
    }

    private static string OutlineLine(SyntaxNode member, SyntaxNode header)
    {
        var span = member.GetLocation().GetLineSpan();
        var start = span.StartLinePosition.Line + 1;
        var end = span.EndLinePosition.Line + 1;
        var range = start == end ? start.ToString() : $"{start}-{end}";
        var text = header.ToString();
        if (header is FieldDeclarationSyntax or PropertyStatementSyntax)
        {
            text = text.Split('=', 2)[0].TrimEnd();
        }

        var parts = text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries);
        return $"{range} {string.Join(" ", parts)}";
    }

    private static SourceEditContent Inspect(SyntaxNode root, string name)
    {
        var lookup = VisualBasicMethod.Find(root, name);
        if (lookup.Node is not { } method)
        {
            return new SourceEditContent { Error = lookup.Error };
        }

        return new SourceEditContent
        {
            RemainingSource = method.ToString(),
            FirstLine = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
        };
    }

    internal static SourceEditContent ReplaceBody(string source, string name, string text, string newline)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new SourceEditContent { Error = "Supply a nonblank method body." };
        }

        if (VisualBasicMethod.ContainsMultilineLiteral(text))
        {
            return new SourceEditContent { Error = "Use --in with --replace to preserve multiline literal data." };
        }

        var body = new MethodBody(isVisualBasic: true);
        return body.Edit(source, name, (_, _, method) =>
        {
            var line = method.SyntaxTree.GetText().Lines.GetLineFromPosition(method.SpanStart);
            var indent = SourceIndentation.Leading(line);
            var bodyIndent = indent + SourceIndentation.Unit(indent);
            var snippet = SourceIndentation.RelativeSnippet(text, newline);
            var statements = snippet.Trim();
            var code = SourceIndentation.Apply(statements, bodyIndent, newline);
            return new SourceEditContent { RemainingSource = code + newline };
        });
    }

    internal static SourceEditContent Properties(string source, List<string> declarations, string newline)
    {
        var properties = new List<string>();
        foreach (var declaration in declarations)
        {
            var parts = declaration.Split('=', 2, StringSplitOptions.TrimEntries);
            // Allow a shared primitive property list across C# and VB files
            var words = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 2 && PropertyTypes.VisualBasicTypes.TryGetValue(words[0], out var vbType))
            {
                parts[0] = $"{words[1]} As {vbType}";
            }

            var match = Regex.Match(parts[0], @"\A(" + VisualBasicSyntax.Identifier + @")[ \t]+AS[ \t]+([A-Z_]\w*)\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var type = match.Groups[2].Value;
            var primitive = type.Equals("Date", StringComparison.OrdinalIgnoreCase)
                || PropertyTypes.VisualBasicTypes.Values.Contains(type, StringComparer.OrdinalIgnoreCase);
            if (!match.Success || type == "_" || (VisualBasicSyntax.IsReserved(type) && !primitive))
            {
                return new SourceEditContent { Error = "Use a VB property such as 'Name As String'." };
            }

            var initial = string.Empty;
            if (parts.Length == 2)
            {
                const string value = """\A(?:"(?:[^"\r\n]|"")*"|String\.Empty|New Object\(\)|Nothing|True|False|-?[0-9]+)\z""";
                if (!Regex.IsMatch(parts[1], value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    return new SourceEditContent { Error = "Use a simple VB initializer or an exact edit." };
                }

                initial = $" = {parts[1]}";
            }

            properties.Add($"Public Property {parts[0]}{initial}");
        }

        return Insert(source, string.Join(newline, properties), newline, properties.Count, false);
    }

    internal static SourceEditContent AddDependency(string source, string type, string newline)
    {
        if (!Regex.IsMatch(type, @"\A[A-Z][A-Za-z0-9_]*\z") || VisualBasicSyntax.IsReserved(type)
            || VisualBasicSyntax.ReadMembers(source) is not { } members || members[0].Kind != "CLASS")
        {
            return new SourceEditContent { Error = "Choose a simple VB class and dependency type." };
        }

        var name = type.Length > 1 && type[0] == 'I' && char.IsUpper(type[1]) ? type[1..] : type;
        var parameter = char.ToLowerInvariant(name[0]) + name[1..];
        var constructors = members.Where(member => member.Name == "NEW").ToList();
        const RegexOptions ignoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        if (constructors.Count > 1 || VisualBasicSyntax.IsReserved(parameter)
            || Regex.IsMatch(source, $@"\b(?:_?{parameter}|INHERITS|IMPLEMENTS)\b", ignoreCase))
        {
            return new SourceEditContent { Error = $"Choose a class with no inheritance, one constructor at most and no '{parameter}' conflicts." };
        }

        var target = members[0];
        var indent = members.Count > 1 ? members[1].Indent : ChildIndent(target);
        var unit = SourceIndentation.Unit(indent);
        var field = $"{indent}Private ReadOnly _{parameter} As {type}{newline}";
        var argument = $"{parameter} As {type}";
        var assignment = $"{indent}{unit}Me._{parameter} = {parameter}{newline}";
        string result;
        if (constructors.Count == 0)
        {
            var constructor = $"{indent}Public Sub New({argument}){newline}{assignment}{indent}End Sub{newline}";
            result = source.Insert(target.Start.EndIncludingLineBreak, field + newline + constructor);
        }
        else
        {
            var constructor = constructors[0];
            var declaration = constructor.Start.ToString();
            var signature = Regex.Match(declaration,
                @"^\s*(?:(?:PUBLIC|PRIVATE|PROTECTED|FRIEND)\s+)*SUB\s+NEW\s*\(([^()]*)\)\s*(?:'.*)?$", ignoreCase);
            var parameters = signature.Groups[1];
            var body = source[constructor.Start.EndIncludingLineBreak..constructor.End.Start];
            if (!signature.Success || Regex.IsMatch(parameters.Value, $@"\b(OPTIONAL|PARAMARRAY|{type})\b|=", ignoreCase)
                || Regex.IsMatch(body, @"\.\s*\[?NEW\b", ignoreCase))
            {
                return new SourceEditContent { Error = "Choose a simple instance constructor without chaining, duplicate dependencies or optional parameters." };
            }

            var position = constructor.Start.Start + parameters.Index + parameters.Length;
            var separator = string.IsNullOrWhiteSpace(parameters.Value) ? string.Empty : ", ";
            result = source.Insert(constructor.Start.EndIncludingLineBreak, assignment)
                .Insert(position, separator + argument)
                .Insert(target.Start.EndIncludingLineBreak, field);
        }

        return VisualBasicSyntax.ReadMembers(result) != null
            ? new SourceEditContent { RemainingSource = result }
            : new SourceEditContent { Error = Unsupported };
    }

    internal static SourceEditContent Add(string source, string code, string newline)
    {
        var method = code.Trim();
        return Insert(source, method, newline, 1, true);
    }

    private static SourceEditContent Insert(
        string source,
        string code,
        string newline,
        int count,
        bool method)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var members = VisualBasicSyntax.ReadMembers(source, names);
        if (members == null)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var container = members[0];
        var indent = members.Count > 1 ? members[1].Indent : ChildIndent(container);
        var separator = method && NeedsMethodSeparator(members) ? newline : string.Empty;
        var insertion = separator + SourceIndentation.Apply(code, indent, newline) + newline;
        var result = source.Insert(container.End.Start, insertion);
        var edited = VisualBasicSyntax.ReadMembers(result);
        if (edited == null || edited.Count != members.Count + count
            || edited[0].End.Start != container.End.Start + insertion.Length)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        if (method && (edited[^1].Start.Start != container.End.Start + separator.Length
            || edited[^1].End.EndIncludingLineBreak != edited[0].End.Start))
        {
            return new SourceEditContent { Error = "Supply only a single VB method." };
        }

        var memberNames = members.Select(member => member.Name);
        names.UnionWith(memberNames);
        foreach (var property in members.Where(member => member.Kind == "PROPERTY"))
        {
            names.Add("_" + property.Name);
            names.Add("GET_" + property.Name);
            names.Add("SET_" + property.Name);
        }

        foreach (var added in edited.Skip(members.Count))
        {
            if (added.Name == "NEW" || added.IsMethod != method || !names.Add(added.Name) || (!method && !names.Add("_" + added.Name)))
            {
                return new SourceEditContent { Error = "Use unused VB member names. Add methods before their calls. Use --add-dependency for constructors." };
            }
        }

        return new SourceEditContent { RemainingSource = result };
    }

    private static bool NeedsMethodSeparator(List<VisualBasicMember> members)
    {
        // The container comes first. Match the last two members' spacing without doubling a trailing gap
        if (members.Count < 3 || members[0].Start.Text is not { } text)
        {
            return false;
        }

        var previousGap = text.Lines[members[^2].End.LineNumber + 1].ToString();
        if (!string.IsNullOrWhiteSpace(previousGap))
        {
            return false;
        }

        var trailingGap = text.Lines[members[^1].End.LineNumber + 1].ToString();
        return !string.IsNullOrWhiteSpace(trailingGap);
    }

    private static string ChildIndent(VisualBasicMember member)
    {
        var indent = member.Indent;
        return indent + SourceIndentation.Unit(indent);
    }

    internal static bool MayReferenceMethod(string source, string name)
    {
        if (!source.Contains(name, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var code = source.ToUpperInvariant();
        var members = VisualBasicSyntax.ReadMembers(source);
        if (members == null || Regex.IsMatch(code, @"\b(?:INHERITS|IMPLEMENTS|OVERRIDES|HANDLES)\b"))
        {
            return true;
        }

        var parsed = VisualBasicMethod.Parse(source);
        if (parsed.Node is not { } root)
        {
            return true;
        }

        // Ignore comments and longer identifiers, but keep strings as possible late-bound uses
        foreach (var token in root.DescendantTokens())
        {
            if (token.IsKind(SyntaxKind.StringLiteralToken) && token.Text.Contains(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!token.ValueText.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (token.Parent is not MethodStatementSyntax method || method.Identifier != token)
            {
                return true;
            }
        }

        return false;
    }
}
