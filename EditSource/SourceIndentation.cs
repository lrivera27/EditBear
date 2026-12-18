using EditBear.FileEdits;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class SourceIndentation
{
    internal static string Leading(TextLine line)
    {
        var text = line.ToString();
        var indentLength = text.Length - text.TrimStart().Length;
        return text[..indentLength];
    }

    internal static string Unit(string indent)
    {
        return indent.Contains('\t') ? "\t" : "    ";
    }

    internal static string AlignContinuations(string code, string indent, string newline)
    {
        // The existing line already supplies the first indent
        var lines = code.Split(newline).ToList();
        var explicitIndent = lines.Skip(1).All(line =>
            string.IsNullOrWhiteSpace(line) || line.StartsWith(indent, StringComparison.Ordinal));
        if (explicitIndent)
        {
            return code.StartsWith(indent, StringComparison.Ordinal) ? code[indent.Length..] : code;
        }

        if (char.IsWhiteSpace(code[0]))
        {
            return code;
        }

        for (var index = 1; index < lines.Count; index++)
        {
            if (!string.IsNullOrWhiteSpace(lines[index]))
            {
                lines[index] = indent + lines[index];
            }
        }

        return string.Join(newline, lines);
    }

    internal static string RelativeSnippet(string code, string newline, bool keepTrailingBlankLines = false)
    {
        if (code.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) < 0 || string.IsNullOrWhiteSpace(code))
        {
            return code;
        }

        var lines = code.ReplaceLineEndings("\n").Split('\n').ToList();

        // The caller supplies the surrounding line breaks and the destination indent
        var first = lines.FindIndex(line => !string.IsNullOrWhiteSpace(line));
        var last = lines.FindLastIndex(line => !string.IsNullOrWhiteSpace(line));
        var margin = lines[first].AsSpan();
        margin = margin[..margin.IndexOfAnyExcept(' ', '\t')];
        for (var index = first + 1; index <= last && !margin.IsEmpty; index++)
        {
            var line = lines[index];
            if (!string.IsNullOrWhiteSpace(line))
            {
                var shared = margin.CommonPrefixLength(line);
                margin = margin[..shared];
            }
        }

        var length = margin.Length;
        // Insertions supply one separator. Additional complete blank lines belong to the snippet
        var end = keepTrailingBlankLines ? Math.Max(last + 1, lines.Count - 1) : last + 1;
        var relative = lines[first..end].Select(line => string.IsNullOrWhiteSpace(line) ? string.Empty : line[length..]);
        return string.Join(newline, relative);
    }

    internal static string Apply(string code, string indent, string newline)
    {
        var lines = code.ReplaceLineEndings("\n").Split('\n');
        var indentedLines = lines.Select(line => string.IsNullOrWhiteSpace(line) ? string.Empty : indent + line);
        return string.Join(newline, indentedLines);
    }
}
