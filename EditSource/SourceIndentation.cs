using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class SourceIndentation
{
    internal static string Leading(TextLine line)
    {
        var text = line.ToString();
        return text[..(text.Length - text.TrimStart().Length)];
    }

    internal static string Unit(string indent)
    {
        return indent.Contains('\t') ? "\t" : "    ";
    }

    internal static string Apply(string code, string indent, string newline)
    {
        var lines = code.ReplaceLineEndings("\n").Split('\n');
        return string.Join(newline, lines.Select(line => string.IsNullOrWhiteSpace(line) ? string.Empty : indent + line));
    }
}
