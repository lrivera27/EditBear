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

    public string Indent
    {
        get
        {
            var line = Start.ToString();
            return line[..(line.Length - line.TrimStart().Length)];
        }
    }
}
