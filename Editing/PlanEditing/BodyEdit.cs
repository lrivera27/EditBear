using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class BodyEdit(EditSource source)
{
    public string? Plan(MethodTarget method, string value)
    {
        if (method.Body is not TextSpan span || string.IsNullOrWhiteSpace(value))
        {
            return "requires a nonblank method body.";
        }

        if (source.MultilineData(value))
        {
            return "cannot indent multiline data. Use --replace.";
        }

        if (method.Expression && SyntaxFactory.ParseExpression(value).ContainsDiagnostics)
        {
            return "requires one expression.";
        }

        if (!source.Basic && !method.Expression && (value.TrimStart().StartsWith('{') || SyntaxFactory.ParseStatement("{" + value + "}").ContainsDiagnostics))
        {
            return "requires valid statements without outer braces.";
        }

        var old = source.Text[span.Start..span.End];
        var replacement = value.Trim().ReplaceLineEndings(source.Newline);
        if (!method.Expression && !old.Contains(source.Newline) && !replacement.Contains(source.Newline))
        {
            replacement = " " + replacement + " ";
        }

        if (!method.Expression && (old.Contains(source.Newline) || replacement.Contains(source.Newline)))
        {
            var indent = source.Indent(span.End);
            var bodyIndent = indent + (indent.Contains('\t') ? "\t" : "    ");
            var first = span.End - old.TrimStart().Length;
            if (first < span.End && source.Line(first).LineNumber > source.Line(span.Start).LineNumber)
            {
                bodyIndent = source.Indent(first);
            }

            var block = source.Block(value, bodyIndent);
            var start = source.Basic ? source.Line(span.Start).End : span.Start;
            span = TextSpan.FromBounds(start, span.End);
            replacement = source.Newline + block + source.Newline + indent;
        }

        source.Changes.Add(new TextChange(span, replacement));
        return null;
    }
}
