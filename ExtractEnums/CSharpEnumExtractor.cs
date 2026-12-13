using System.Text;
using System.Text.RegularExpressions;
using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

public class CSharpEnumExtractor
{
    private const string Identifier = @"[A-Za-z_][A-Za-z0-9_]*";
    private const string QualifiedName = Identifier + @"(?:[ \t]*\.[ \t]*" + Identifier + ")*";
    private const string HeaderPattern = @"\A\s*(?:using\s+[^;{}]+;\s*)*namespace\s+" + QualifiedName
        + @"[ \t]*;(?:\s*using\s+[^;{}]+;)*";
    private const string EnumPattern = @"^[ \t]*(?:\[[^\]\r\n]*\][ \t]*(?:\r?\n[ \t]*)?)*"
        + @"(?:(?:public|internal)\s+)?enum\s+(?<name>" + Identifier + @")\b(?:\s*:\s*" + QualifiedName + @")?\s*\{";
    private const string FileLocalTypePattern = @"(?<![\w@])file(?:\s+(?:abstract|new|partial|readonly|ref|sealed|static|unsafe))*"
        + @"\s+(?:class|struct|interface|enum|record|delegate)\b";
    private const string UnsupportedSource = "This extractor supports file-scoped C# namespaces and simple enum declarations. "
        + "Choose a source file without preprocessor directives, raw or interpolated strings, or unsupported declaration syntax.";

    private static readonly Regex NonCode = new(
        """
        (?<unsupported>\$@"|@\$"|[@$]? "{3,}|\$"|(?m:^[ \t]*\#))
        | //[^\r\n]*
        | /\*[\s\S]*?\*/
        | @"(?:""|[^"])*"
        | "(?:\\[^\r\n]|[^"\\\r\n])*"
        | '(?:\\[^\r\n]|[^'\\\r\n])*'
        | (?<unsupported>/\*|["'#$])
        """,
        RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant);

    public SourceEditContent Plan(string source, IReadOnlyList<string> enumNames)
    {
        var trivia = NonCode.Matches(source);
        var code = MaskNonCode(source, trivia);
        if (code.Length == 0)
        {
            return Failure(UnsupportedSource);
        }

        if (Regex.IsMatch(code, FileLocalTypePattern, RegexOptions.CultureInvariant))
        {
            return Failure("Enum extraction requires a source file without file-local type declarations.");
        }

        var header = Regex.Match(code, HeaderPattern, RegexOptions.CultureInvariant);
        if (!header.Success)
        {
            return Failure("Use a C# source file with a file-scoped namespace and ordinary using directives.");
        }

        var requestedNames = new HashSet<string>(enumNames, StringComparer.Ordinal);
        var comments = trivia.Cast<Match>()
            .Where(match => match.Value.StartsWith("//", StringComparison.Ordinal)
                || match.Value.StartsWith("/*", StringComparison.Ordinal))
            .ToDictionary(match => match.Index + match.Value.TrimEnd().Length);

        var ranges = FindEnumRanges(source, code, header.Length, requestedNames, comments);
        foreach (var name in enumNames)
        {
            if (!ranges.ContainsKey(name))
            {
                return Failure($"Could not find a supported top-level enum named '{name}'.");
            }
        }

        return SplitSource(source, header.Length, enumNames, ranges);
    }

    private static SourceEditContent SplitSource(
        string source,
        int headerLength,
        IReadOnlyList<string> enumNames,
        Dictionary<string, Range> ranges)
    {
        var lineBreak = "\n";
        if (source.Contains("\r\n", StringComparison.Ordinal))
        {
            lineBreak = "\r\n";
        }

        var preamble = source[..headerLength].TrimEnd();
        var enumSources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in enumNames)
        {
            var declaration = source[ranges[name]].TrimEnd();
            enumSources.Add(name, preamble + lineBreak + lineBreak + declaration + lineBreak);
        }

        var remaining = new StringBuilder(source);
        foreach (var range in ranges.Values.OrderByDescending(range => range.Start.Value))
        {
            remaining.Remove(range.Start.Value, range.End.Value - range.Start.Value);
        }

        return new SourceEditContent
        {
            RemainingSource = remaining.ToString(),
            Sources = enumSources,
        };
    }

    private static string MaskNonCode(string source, MatchCollection trivia)
    {
        var code = source.ToCharArray();
        foreach (Match match in trivia)
        {
            if (match.Groups["unsupported"].Success)
            {
                return string.Empty;
            }

            var end = match.Index + match.Length;
            for (var index = match.Index; index < end; index++)
            {
                if (code[index] is not ('\r' or '\n'))
                {
                    code[index] = ' ';
                }
            }
        }

        return new string(code);
    }

    private static Dictionary<string, Range> FindEnumRanges(
        string source,
        string code,
        int headerEnd,
        HashSet<string> requestedNames,
        Dictionary<int, Match> comments)
    {
        var enumHeaders = new Regex(EnumPattern, RegexOptions.Multiline | RegexOptions.CultureInvariant);
        var ranges = new Dictionary<string, Range>(StringComparer.Ordinal);
        var position = headerEnd;
        var previousBoundary = headerEnd;
        var depth = 0;

        foreach (Match declaration in enumHeaders.Matches(code, headerEnd))
        {
            // Track declarations only between top-level members
            for (; position < declaration.Index; position++)
            {
                if (code[position] == '{')
                {
                    depth++;
                }

                if (code[position] == '}')
                {
                    depth--;
                }

                if (depth == 0 && code[position] is '}' or ';')
                {
                    previousBoundary = position + 1;
                }
            }

            var name = declaration.Groups["name"].Value;
            if (depth != 0 || !requestedNames.Contains(name))
            {
                continue;
            }

            var headerStart = declaration.Index;
            while (code[headerStart] is ' ' or '\t')
            {
                headerStart++;
            }

            var indent = source[declaration.Index..headerStart];
            var precedingCode = code[previousBoundary..declaration.Index];
            if (!string.IsNullOrWhiteSpace(indent) || !string.IsNullOrWhiteSpace(precedingCode))
            {
                return new Dictionary<string, Range>(StringComparer.Ordinal);
            }

            var closingBrace = FindClosingBrace(code, declaration.Index + declaration.Length - 1);
            if (closingBrace < 0)
            {
                return new Dictionary<string, Range>(StringComparer.Ordinal);
            }

            var end = FindEndOfDeclaration(source, code, closingBrace + 1);
            var start = IncludeLeadingComments(source, declaration.Index, previousBoundary, comments);
            var hasUnmovedDocumentation = comments.Values.Any(comment =>
                comment.Index >= previousBoundary && comment.Index < start
                && (comment.Value.StartsWith("///", StringComparison.Ordinal)
                    || comment.Value.StartsWith("/**", StringComparison.Ordinal)));

            if (end < 0 || hasUnmovedDocumentation || !ranges.TryAdd(name, start..end))
            {
                return new Dictionary<string, Range>(StringComparer.Ordinal);
            }
        }

        return ranges;
    }

    private static int FindClosingBrace(string code, int openingBrace)
    {
        var depth = 1;
        for (var index = openingBrace + 1; index < code.Length; index++)
        {
            if (code[index] == '{')
            {
                depth++;
            }

            if (code[index] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return index;
                }
            }
        }

        return -1;
    }

    private static int FindEndOfDeclaration(string source, string code, int afterBrace)
    {
        var terminator = afterBrace;
        while (terminator < code.Length && char.IsWhiteSpace(code[terminator]))
        {
            terminator++;
        }

        if (terminator < code.Length && code[terminator] == ';')
        {
            afterBrace = terminator + 1;
        }

        var end = source.IndexOf('\n', afterBrace);
        if (end < 0)
        {
            end = source.Length;
        }

        var trailing = source[afterBrace..end].Trim();
        if (trailing.Length > 0 && !trailing.StartsWith("//", StringComparison.Ordinal))
        {
            return -1;
        }

        if (end < source.Length)
        {
            end++;
        }

        return end;
    }

    private static int IncludeLeadingComments(
        string source,
        int start,
        int boundary,
        Dictionary<int, Match> comments)
    {
        while (start > boundary && start > 1)
        {
            var end = start - 1;
            while (end > boundary && source[end - 1] is ' ' or '\t' or '\r')
            {
                end--;
            }

            if (!comments.TryGetValue(end, out var comment) || comment.Index < boundary)
            {
                break;
            }

            var lineStart = source.LastIndexOf('\n', comment.Index) + 1;
            if (lineStart < boundary || !string.IsNullOrWhiteSpace(source[lineStart..comment.Index]))
            {
                break;
            }

            start = lineStart;
        }

        return start;
    }

    private static SourceEditContent Failure(string error)
    {
        return new SourceEditContent
        {
            Error = error,
        };
    }
}
