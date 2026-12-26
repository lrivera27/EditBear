using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class BodyEdit(EditSource source)
{
    public Result<List<TextChange>> Plan(MethodTarget method, string value)
    {
        if (method.Body is not TextSpan span || string.IsNullOrWhiteSpace(value))
            return new Result<List<TextChange>>.Failure("requires a nonblank method body.");

        if (source.MultilineData(value))
            return new Result<List<TextChange>>.Failure("cannot indent multiline data. Use --replace.");

        if (method.Expression && SyntaxFactory.ParseExpression(value).ContainsDiagnostics)
            return new Result<List<TextChange>>.Failure("requires one expression.");

        if (!source.Basic && !method.Expression && (value
            .TrimStart()
            .StartsWith('{') || SyntaxFactory.ParseStatement("{" + value + "}").ContainsDiagnostics))
            return new Result<List<TextChange>>.Failure("requires valid statements without outer braces.");

        var old = source.Text[span.Start..span.End];
        var replacement = value
            .Trim()
            .ReplaceLineEndings(source.Newline);

        if (!method.Expression && !old.Contains(source.Newline) && !replacement.Contains(source.Newline))
            replacement = " " + replacement + " ";

        if (!method.Expression && (old.Contains(source.Newline) || replacement.Contains(source.Newline)))
        {
            var indent = source.Indent(span.End);
            var bodyIndent = BodyIndent(span, old, indent);
            var block = source.Block(value, bodyIndent);
            var start = source.Basic ? source.Line(span.Start).End : span.Start;
            span = TextSpan.FromBounds(start, span.End);
            replacement = source.Newline + block + source.Newline + indent;
        }

        var change = new TextChange(span, replacement);

        return new Result<List<TextChange>>.Success([change]);
    }

    private string BodyIndent(TextSpan span, string old, string indent)
    {
        var first = span.End - old.TrimStart().Length;

        if (first < span.End && source.Line(first).LineNumber > source.Line(span.Start).LineNumber)
            return source.Indent(first);

        return indent + (indent.Contains('\t') ? "\t" : "    ");
    }
}
