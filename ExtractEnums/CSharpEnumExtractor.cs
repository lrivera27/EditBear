using System.Text;
using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

public class CSharpEnumExtractor
{
    public SourceEditContent Plan(string source, IReadOnlyList<string> enumNames)
    {
        var declarations = EnumDeclarations.Find(source, enumNames);
        if (declarations.Error.Length > 0)
        {
            return new SourceEditContent { Error = declarations.Error };
        }

        return SplitSource(source, enumNames, declarations);
    }

    private static SourceEditContent SplitSource(
        string source,
        IReadOnlyList<string> enumNames,
        EnumDeclarations declarations)
    {
        var lineBreak = "\n";
        if (source.Contains("\r\n", StringComparison.Ordinal))
        {
            lineBreak = "\r\n";
        }

        var preamble = source[..declarations.HeaderLength].TrimEnd();
        var enumSources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in enumNames)
        {
            var declaration = source[declarations.Ranges[name]].TrimEnd();
            enumSources.Add(name, preamble + lineBreak + lineBreak + declaration + lineBreak);
        }

        var remaining = new StringBuilder(source);
        foreach (var range in declarations.Ranges.Values.OrderByDescending(range => range.Start.Value))
        {
            remaining.Remove(range.Start.Value, range.End.Value - range.Start.Value);
        }

        return new SourceEditContent
        {
            RemainingSource = remaining.ToString(),
            Sources = enumSources,
        };
    }
}
