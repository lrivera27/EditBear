using System.Text.RegularExpressions;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class VisualBasicSource
{
    private const string Unsupported = "Use one simple VB Class or Module with single-line declarations. Use exact edits for unsupported syntax.";
    private const string Identifier = @"(?:[A-Z_]\w*|\[[A-Z_]\w*\])";
    private const string Header = @"^(?:(?:PUBLIC|PRIVATE|FRIEND|PROTECTED|SHARED|READONLY|OVERRIDES|OVERLOADS|OVERRIDABLE|NOTINHERITABLE|ASYNC)\s+)*" +
        @"(?:(CLASS|MODULE|SUB|FUNCTION|PROPERTY|DIM|CONST)\s+)?(" + Identifier + @")(.*)$";

    // VB reserved words are valid declaration names only inside brackets
    private const string Reserved =
        " AddressOf AddHandler Alias And AndAlso As Boolean ByRef Byte ByVal Call Case Catch CBool CByte CChar CDate " +
        "CDec CDbl Char CInt Class CLng CObj Const Continue CSByte CShort CSng CStr CType CUInt CULng CUShort Date " +
        "Decimal Declare Default Delegate Dim DirectCast Do Double Each Else ElseIf End Enum Erase Error Event Exit False " +
        "Finally For Friend Function Get GetType GetXmlNamespace Global GoTo Handles If Implements Imports In Inherits " +
        "Integer Interface Is IsNot Let Lib Like Long Loop Me Mod Module MustInherit MustOverride MyBase MyClass NameOf " +
        "Namespace Narrowing Next New Not Nothing NotInheritable NotOverridable Object Of On Operator Option Optional Or " +
        "OrElse Overloads Overridable Overrides ParamArray Partial Private Property Protected Public RaiseEvent ReadOnly " +
        "ReDim REM RemoveHandler Resume Return SByte Select Set Shadows Shared Short Single Static Step Stop String Structure " +
        "Sub SyncLock Then Throw To True Try TryCast TypeOf UInteger ULong UShort Using When While Widening With WithEvents " +
        "WriteOnly Xor EndIf Gosub Variant Wend ";

    internal static bool IsReserved(string name)
    {
        return Reserved.Contains($" {name} ", StringComparison.OrdinalIgnoreCase);
    }

    internal static VisualBasicInspection Inspect(string source, List<string?> selectors)
    {
        var members = ReadMembers(source, bodyOnly: true);
        if (members == null)
        {
            return new VisualBasicInspection { Sections = [new SourceEditContent { Error = Unsupported }] };
        }

        return new VisualBasicInspection
        {
            IsModule = members[0].Kind == "MODULE",
            Sections = selectors.DefaultIfEmpty().Select(name => Inspect(source, members, name)),
        };
    }

    private static SourceEditContent Inspect(string source, List<VisualBasicMember> members, string? name)
    {
        if (name is null)
        {
            var outline = members.Select(member =>
            {
                var start = member.Start.LineNumber + 1;
                var end = member.End.LineNumber + 1;
                return start == end ? $"{start} {member.Signature}" : $"{start}-{end} {member.Signature}";
            });

            return new SourceEditContent { RemainingSource = string.Join('\n', outline) };
        }

        var method = FindMethod(members, name);
        return method is null
            ? MethodError(members, name)
            : new SourceEditContent
            {
                RemainingSource = source[method.Start.Start..method.End.End].TrimStart(),
                FirstLine = method.Start.LineNumber + 1,
            };
    }

    internal static SourceEditContent ReplaceBody(string source, string name, string text, string newline)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new SourceEditContent { Error = "Supply a nonblank method body." };
        }

        return EditBody(source, name, method =>
        {
            var indent = ChildIndent(method);
            var statements = text.Trim();
            var code = SourceIndentation.Apply(statements, indent, newline);
            return new SourceEditContent { RemainingSource = code + newline };
        });
    }

    internal static Func<TextSpan, bool> CodeFilter(string body)
    {
        const string pattern = $"""
            "(?:""|[^"{FileContent.LineBreakCharacters}])*"|(?:'|(?<!\[)\bREM\b)[^{FileContent.LineBreakCharacters}]*
            """;
        var first = Regex.Match(body, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return span =>
        {
            // Matches arrive left to right but can overlap. Retire only tokens before this span
            while (first.Success && first.Index + first.Length <= span.Start)
            {
                first = first.NextMatch();
            }

            for (var token = first; token.Success && token.Index < span.End; token = token.NextMatch())
            {
                var tokenSpan = new TextSpan(token.Index, token.Length);
                if (body[token.Index] != '"' || !span.Contains(tokenSpan))
                {
                    return false;
                }
            }

            return true;
        };
    }

    internal static SourceEditContent Scope(string source, string name, Func<string, int, SourceEditContent> edit)
    {
        return EditBody(source, name, method =>
        {
            var start = method.Start.EndIncludingLineBreak;
            return edit(source[start..method.End.Start], start);
        });
    }

    private static SourceEditContent EditBody(
        string source,
        string name,
        Func<VisualBasicMember, SourceEditContent> edit)
    {
        var members = ReadMembers(source, bodyOnly: true);
        if (members == null)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var method = FindMethod(members, name);
        if (method is null)
        {
            return MethodError(members, name);
        }

        var change = edit(method);
        if (change.Error.Length > 0)
        {
            return change;
        }

        // Keep the original End Sub/Function on its own line, even for literal edits
        var start = method.Start.EndIncludingLineBreak;
        var prefix = source.AsSpan(0, start);
        var suffix = source.AsSpan(method.End.Start);
        var result = string.Concat(prefix, change.RemainingSource, suffix);
        var edited = ReadMembers(result, bodyOnly: true);
        if (edited == null || FindMethod(edited, name)?.End.Start != start + change.RemainingSource.Length)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        return new SourceEditContent { RemainingSource = result };
    }

    private static VisualBasicMember? FindMethod(List<VisualBasicMember> members, string name)
    {
        var normalized = name.ToUpperInvariant();
        var selector = new MethodSelector(normalized);
        var candidates = MethodCandidates(members, selector);
        if (selector.HasSignature)
        {
            candidates = candidates.Where(member =>
            {
                var signature = member.ParameterSignature();
                return selector.MatchesSignature(signature);
            });
        }

        var matches = candidates.Take(2).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private static IEnumerable<VisualBasicMember> MethodCandidates(List<VisualBasicMember> members, MethodSelector selector)
    {
        return members.Where(member => member.IsMethod && selector.MatchesName(members[0].Name, member.Name));
    }

    private static SourceEditContent MethodError(List<VisualBasicMember> members, string name)
    {
        var normalized = name.ToUpperInvariant();
        var selector = new MethodSelector(normalized);
        var signatures = MethodCandidates(members, selector)
            .Select(member => member.ParameterSignature())
            .Where(signature => signature.Length > 0)
            .Select(signature => selector.Method + signature);
        return new SourceEditContent
        {
            Error = $"Choose one unique VB method for '{name}'." + MethodSelector.Suggestions(signatures),
        };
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

            var match = Regex.Match(parts[0], @"\A(" + Identifier + @")[ \t]+AS[ \t]+([A-Z_]\w*)\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var type = match.Groups[2].Value;
            var primitive = type.Equals("Date", StringComparison.OrdinalIgnoreCase)
                || PropertyTypes.VisualBasicTypes.Values.Contains(type, StringComparer.OrdinalIgnoreCase);
            if (!match.Success || type == "_" || (IsReserved(type) && !primitive))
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
        if (!Regex.IsMatch(type, @"\A[A-Z][A-Za-z0-9_]*\z") || IsReserved(type)
            || ReadMembers(source) is not { } members || members[0].Kind != "CLASS")
        {
            return new SourceEditContent { Error = "Choose a simple VB class and dependency type." };
        }

        var name = type.Length > 1 && type[0] == 'I' && char.IsUpper(type[1]) ? type[1..] : type;
        var parameter = char.ToLowerInvariant(name[0]) + name[1..];
        var constructors = members.Where(member => member.Name == "NEW").ToList();
        const RegexOptions ignoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        if (constructors.Count > 1 || IsReserved(parameter)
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

        return ReadMembers(result) != null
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
        var members = ReadMembers(source, names);
        if (members == null)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var container = members[0];
        var indent = members.Count > 1 ? members[1].Indent : ChildIndent(container);
        var separator = method && NeedsMethodSeparator(members) ? newline : string.Empty;
        var insertion = separator + SourceIndentation.Apply(code, indent, newline) + newline;
        var result = source.Insert(container.End.Start, insertion);
        var edited = ReadMembers(result);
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

    private static bool CompleteSignature(string rest)
    {
        return rest.StartsWith('(')
            && rest.Count(c => c == '(') == rest.Count(c => c == ')')
            && !Regex.IsMatch(rest, @"(?:,|\.|\s(?:AS|IMPLEMENTS|HANDLES))$");
    }

    private static string ClassHeader(string code)
    {
        if (code.Contains("PARTIAL"))
        {
            code = Regex.Replace(code, @"^(?:(?:PUBLIC|FRIEND)\s+)?PARTIAL\s+(?:(?:PUBLIC|FRIEND)\s+)?CLASS\s+", "CLASS ");
        }

        var separator = code.IndexOf(':');
        if (separator < 0 || !Regex.IsMatch(code[separator..], $@"^:\s*IMPLEMENTS\s+{Identifier}(?:\.{Identifier})*$"))
        {
            return code;
        }

        var declaration = code[..separator].TrimEnd();
        var header = Regex.Match(declaration, Header);
        return header.Groups[1].Value == "CLASS" ? declaration : code;
    }

    private static string MethodCode(string text)
    {
        // Single-line interpolated strings and named arguments cannot delimit a method
        var code = Regex.Replace(text, @"\$?""[^""]*""|'.*", " ").Trim().ToUpperInvariant();
        code = code.Replace(":=", "=");

        // Allow an expression lambda passed to a call, never a multiline Function block
        return Regex.Replace(code, @"(?<=\()\s*FUNCTION\s*\([\w, ]*\)(?=\s+(?!AS\b)[A-Z_])", string.Empty);
    }

    private static bool IsInterfaceMember(string code)
    {
        var header = Regex.Match(code, Header);
        var rest = header.Groups[3].Value.Trim();
        return header.Groups[1].Value switch
        {
            "SUB" or "FUNCTION" => CompleteSignature(rest),
            "PROPERTY" => rest.StartsWith("AS "),
            _ => false,
        };
    }

    private static bool IsSingleDeclaration(string rest, bool bodyOnly)
    {
        if (!rest.StartsWith("AS "))
        {
            return false;
        }

        // Commas inside a constructor call separate arguments, not field declarations
        return !rest.Contains(',') || (bodyOnly && Regex.IsMatch(rest, @"^AS NEW [\w.]+\s*\([^()]*\)$"));
    }

    // Recognize a narrow line-oriented subset. Never guess across continuations or embedded languages
    private static List<VisualBasicMember>? ReadMembers(
        string source,
        HashSet<string>? usedNames = null,
        bool bodyOnly = false)
    {
        var members = new List<VisualBasicMember>();
        VisualBasicMember? method = null;
        var closed = false;
        var inInterface = false;
        foreach (var line in SourceText.From(source).Lines)
        {
            var text = line.ToString();
            var code = bodyOnly && method is not null
                ? MethodCode(text)
                : Regex.Replace(text, @"""[^""]*""|'.*", " ").Trim().ToUpperInvariant();
            if (code.Length == 0 || code.StartsWith("REM ") || code == "REM")
            {
                continue;
            }

            // Inspection and body edits need only the local method boundaries
            if (bodyOnly && members.Count == 0 && !inInterface)
            {
                code = ClassHeader(code);
            }

            if (code.EndsWith('_') || text.Contains('＂')
                || Regex.IsMatch(code, @"[^\x00-\x7F]|[""#:$]|<[A-Z_!/?%]|\b(?:PARTIAL|DELEGATE)\b"))
            {
                return null;
            }

            // Interface signatures have no bodies and must never compete with the class method
            if (inInterface)
            {
                if (code == "END INTERFACE")
                {
                    inInterface = false;
                    continue;
                }

                if (!IsInterfaceMember(code))
                {
                    return null;
                }

                continue;
            }

            if (bodyOnly && members.Count == 0 && Regex.IsMatch(code, $@"^(?:(?:PUBLIC|FRIEND)\s+)?INTERFACE\s+{Identifier}$"))
            {
                inInterface = true;
                continue;
            }

            // Imported or inherited members can be used without a local declaration
            if (usedNames != null && (method != null || code.Contains('=')))
            {
                var identifiers = Regex.Matches(code, @"[A-Z_]\w*").Select(match => match.Value);
                usedNames.UnionWith(identifiers);
            }

            if (method is not null)
            {
                if (code == "END " + method.Kind)
                {
                    method.End = line;
                    method = null;
                }
                else if (!code.EndsWith("EXIT " + method.Kind, StringComparison.Ordinal)
                    && Regex.IsMatch(code, @"\b(SUB|FUNCTION|MODULE|CLASS)\b"))
                {
                    return null;
                }

                continue;
            }

            if (Regex.IsMatch(code, @"^(OPTION |IMPORTS |NAMESPACE |END NAMESPACE$|IMPLEMENTS |INHERITS )"))
            {
                continue;
            }

            if (members.Count > 0 && !closed && code == "END " + members[0].Kind)
            {
                members[0].End = line;
                closed = true;
                continue;
            }

            if (closed)
            {
                return null;
            }

            var member = ReadHeader(code, line, members.Count == 0, bodyOnly);
            if (member == null)
            {
                return null;
            }

            members.Add(member);
            if (member.IsMethod)
            {
                method = member;
            }
        }

        return closed ? members : null;
    }

    private static VisualBasicMember? ReadHeader(string code, TextLine line, bool expectContainer, bool bodyOnly)
    {
        var header = Regex.Match(code, Header);
        if (!header.Success)
        {
            return null;
        }

        var kind = header.Groups[1].Value;
        var name = header.Groups[2].Value;
        var rest = header.Groups[3].Value.Trim();
        var container = kind is "CLASS" or "MODULE";
        var constructor = kind == "SUB" && name == "NEW";
        if (container != expectContainer || !constructor && (IsReserved(name) || name == "_")
            || container && rest.Length > 0
            || kind is "SUB" or "FUNCTION" && !CompleteSignature(rest)
            || !container && kind is not ("SUB" or "FUNCTION") && !IsSingleDeclaration(rest, bodyOnly))
        {
            return null;
        }

        return new VisualBasicMember
        {
            Kind = kind,
            Name = name.Trim('[', ']'),
            Start = line,
            End = line,
        };
    }

    internal static bool MayReferenceMethod(string source, string name)
    {
        if (!source.Contains(name, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var code = source.ToUpperInvariant();
        var members = ReadMembers(source);
        if (members == null || Regex.IsMatch(code, @"\b(?:INHERITS|IMPLEMENTS|OVERRIDES|HANDLES)\b"))
        {
            return true;
        }

        // Every matching declaration accounts for one occurrence. Keep even strings and comments as possible uses
        var method = name.ToUpperInvariant();
        var declarations = members.Count(member => member.IsMethod && member.Name == method);
        if (declarations == 0)
        {
            return true;
        }

        var methodName = method.AsSpan();
        return code.AsSpan().Count(methodName) != declarations;
    }
}
