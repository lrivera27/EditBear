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

    internal static string Apply(string code, string indent, string newline)
    {
        var lines = code.ReplaceLineEndings("\n").Split('\n');
        var indentedLines = lines.Select(line => string.IsNullOrWhiteSpace(line) ? string.Empty : indent + line);
        return string.Join(newline, indentedLines);
    }
}
