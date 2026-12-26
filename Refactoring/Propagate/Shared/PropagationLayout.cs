using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class PropagationLayout
{
    public const string Indent = "    ";

    public string? MultilineIndent(SyntaxNode node, SyntaxToken open, SyntaxToken close)
    {
        var text = node.SyntaxTree.GetText();
        var line = text.Lines.GetLineFromPosition(close.SpanStart);

        if (line.Start <= open.SpanStart)
            return null;

        return LeadingWhitespace(line) + Indent;
    }

    public string LeadingWhitespace(TextLine line)
    {
        var whitespace = line
            .ToString()
            .TakeWhile(char.IsWhiteSpace)
            .ToArray();

        return new string(whitespace);
    }
}
