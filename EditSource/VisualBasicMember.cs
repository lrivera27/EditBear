using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal class VisualBasicMember
{
    public string Kind { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public TextLine Start { get; set; }
    public TextLine End { get; set; }
    public bool IsMethod => Kind is "SUB" or "FUNCTION";

    public string Signature
    {
        get
        {
            var text = Start.ToString();
            var end = IsMethod ? text.IndexOf('\'') : text.IndexOfAny(['\'', '=']);
            return (end < 0 ? text : text[..end]).Trim();
        }
    }

    public string ParameterSignature()
    {
        var normalized = Signature.ToUpperInvariant();
        var list = Regex.Match(normalized, @"^[^(]*\(([^()]*)\)");
        if (!list.Success)
        {
            return string.Empty;
        }

        var parameters = list.Groups[1].Value.Trim();
        if (parameters.Length == 0)
        {
            return "()";
        }

        var types = new List<string>();
        foreach (var parameter in parameters.Split(',', StringSplitOptions.TrimEntries))
        {
            var match = Regex.Match(parameter, @"^(?:(BYREF|BYVAL)\s+)?\w+\s+AS\s+([\w.]+)$");
            if (!match.Success)
            {
                return string.Empty;
            }

            var prefix = match.Groups[1].Value == "BYREF" ? "BYREF " : string.Empty;
            types.Add(prefix + match.Groups[2].Value);
        }

        return $"({string.Join(", ", types)})";
    }

    public string Indent => SourceIndentation.Leading(Start);
}
