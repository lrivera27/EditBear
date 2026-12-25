using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Editing;

public class LiteralEdit(EditSource source, EditOperation operation, int fileIndex)
{
    public string? Plan(MethodTarget? method)
    {
        var comments = operation.Option == "--replace-comment";
        var scope = comments ? method?.Node.FullSpan : method?.Body;
        var range = scope ?? source.Root.FullSpan;
        var old = operation.Values[0].ReplaceLineEndings(source.Newline);
        var value = operation.Values[^1].ReplaceLineEndings(source.Newline);
        var matches = new List<TextSpan>();
        var error = Find(range, old, matches, false);
        if (error != null)
        {
            return error;
        }

        switch (operation.Option)
        {
            case "--before":
            case "--after":
                return Insert(range, matches[0], value);
            case "--between":
                return Between(range, matches[0], value);
        }

        foreach (var match in matches)
        {
            var replacement = value;
            if (method != null && !comments && value.Contains(source.Newline))
            {
                replacement = Rebase(match, value);
            }

            source.Changes.Add(new TextChange(match, replacement));
        }

        return null;
    }

    private string? Find(TextSpan range, string literal, List<TextSpan> matches, bool end)
    {
        var anchor = end ? "end anchor" : "anchor";
        if (string.IsNullOrWhiteSpace(literal))
        {
            return $"requires a nonblank {anchor}. Use nearby code.";
        }

        var found = false;
        var position = range.Start;
        while (position < range.End)
        {
            var start = source.Text.IndexOf(literal, position, range.End - position, StringComparison.Ordinal);
            if (start < 0)
            {
                break;
            }

            found = true;
            position = start + 1;
            var match = new TextSpan(start, literal.Length);
            if (Allowed(match))
            {
                matches.Add(match);
            }
        }

        var total = operation.Option == "--replace-total";
        var count = operation.Expected(operation.Counts, fileIndex) ?? 1;
        if (matches.Count > 1 && matches.Zip(matches.Skip(1), (a, b) => a.OverlapsWith(b)).Any(b => b))
        {
            return $"matched {anchor} more than once with overlapping matches.";
        }

        if (total || matches.Count == count)
        {
            return null;
        }

        if (matches.Count > count)
        {
            var first = Position(matches[count - 1].Start);
            var second = Position(matches[count].Start);
            var hint = operation.Option switch
            {
                "--before" => "Include following text",
                "--after" => "Include preceding text",
                "--between" => end ? "Include following text" : "Include preceding text",
                _ => "Keep surrounding code in the replacement"
            };
            var reason = count > 1 ? $"more than {count} matches" : end ? "end anchor more than once" : "more than once";
            return $"matched {reason} at {first}, {second}. {hint}.";
        }

        if (count > 1)
        {
            return $"expected {count} but found {matches.Count}.";
        }

        if (found)
        {
            return "found no code match. Check whole literals, comments or string content. Use --replace-comment or include quotes in both arguments.";
        }

        var scopeHint = operation.Selector == null ? "" : " --in excludes the signature.";
        return end ? "found no exact end anchor." : "found no exact match." + scopeHint;
    }

    private string Position(int offset)
    {
        var line = source.Line(offset);
        return $"{line.LineNumber + 1}:{offset - line.Start + 1}";
    }

    private bool Allowed(TextSpan span)
    {
        if (operation.Option == "--replace-comment")
        {
            return source.Comments.Any(c => c.FullSpan.Contains(span));
        }

        if (operation.Selector == null)
        {
            return true;
        }

        foreach (var comment in source.Comments.Where(c => c.FullSpan.OverlapsWith(span)))
        {
            if (operation.Option == "--between" && comment.FullSpan == span)
            {
                return true;
            }

            var prefix = source.Text[span.Start..Math.Max(span.Start, comment.FullSpan.Start)];
            if (!span.Contains(comment.FullSpan) || string.IsNullOrWhiteSpace(prefix))
            {
                return false;
            }

            if (operation.Option == "--replace" && !operation.Values[1].StartsWith(operation.Values[0] + "\n", StringComparison.Ordinal)
                && !operation.Values[1].StartsWith(operation.Values[0] + "\r", StringComparison.Ordinal))
            {
                return false;
            }
        }

        foreach (var token in source.Root.DescendantTokens(span))
        {
            if (!token.Span.OverlapsWith(span))
            {
                continue;
            }

            if (token.Parent is CS.InterpolatedStringTextSyntax or VB.InterpolatedStringTextSyntax or VB.XmlNodeSyntax)
            {
                return false;
            }

            if (!span.Contains(token.Span) && (token.Parent is CS.LiteralExpressionSyntax or VB.LiteralExpressionSyntax
                || char.IsDigit(source.Text[span.Start])))
            {
                return false;
            }
        }

        return !source.Root.DescendantTrivia(span).Any(t => t.IsDirective && t.FullSpan.OverlapsWith(span));
    }

    private string Rebase(TextSpan match, string value)
    {
        var indent = source.Indent(match.Start);
        if (source.Line(match.Start).Start + indent.Length != match.Start || value.EndsWith(source.Newline, StringComparison.Ordinal)
            || value.StartsWith(source.Newline, StringComparison.Ordinal) || source.MultilineData(value))
        {
            return value;
        }

        var lines = value.Split(source.Newline);
        if (lines.Skip(1).Where(l => l.Length > 0).All(l => l.StartsWith(indent, StringComparison.Ordinal)))
        {
            return value.TrimStart(' ', '\t');
        }

        return source.Block(value, indent).TrimStart(' ', '\t');
    }

    private string? Insert(TextSpan range, TextSpan match, string value)
    {
        if (string.IsNullOrWhiteSpace(value) || source.MultilineData(value))
        {
            return "requires a snippet without multiline literals. Use --replace.";
        }

        var before = operation.Option == "--before";
        var literal = source.Text[match.Start..match.End];
        var first = match.End - literal.TrimStart().Length;
        var last = match.Start + literal.TrimEnd().Length - 1;
        var line = source.Line(before ? first : last);
        var point = before ? line.Start : line.End;
        if (point < range.Start || point > range.End)
        {
            return "crosses a method boundary.";
        }

        var indent = source.Indent(line.Start);
        var block = source.Block(value, indent);
        var insertion = before ? block + source.Newline : source.Newline + block;
        source.Changes.Add(new TextChange(new TextSpan(point, 0), insertion));
        return null;
    }

    private string? Between(TextSpan range, TextSpan left, string value)
    {
        var right = new List<TextSpan>();
        var end = operation.Values[1].ReplaceLineEndings(source.Newline);
        var error = Find(range, end, right, true);
        if (error != null)
        {
            return error;
        }

        if (left.OverlapsWith(right[0]) || left.End > right[0].Start)
        {
            return "requires ordered, non-overlapping anchors.";
        }

        var leftText = source.Text[left.Start..left.End];
        if (operation.Selector != null && (leftText.StartsWith("//") || leftText.StartsWith('\''))
            && !value.Contains(source.Newline))
        {
            return "would hide the end anchor inside a comment.";
        }

        var span = TextSpan.FromBounds(left.End, right[0].Start);
        source.Changes.Add(new TextChange(span, value));
        return null;
    }
}
