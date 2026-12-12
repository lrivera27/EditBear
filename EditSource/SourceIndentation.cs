namespace EditBear.EditSource;

internal static class SourceIndentation
{
    internal static string Apply(string code, string indent, string newline)
    {
        var lines = code.ReplaceLineEndings("\n").Split('\n');
        return string.Join(newline, lines.Select(line => string.IsNullOrWhiteSpace(line) ? string.Empty : indent + line));
    }
}
