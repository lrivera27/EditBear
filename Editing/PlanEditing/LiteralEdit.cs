using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Editing;

public class LiteralEdit(EditSource source, EditOperation operation, int fileIndex)
{
    public Result<List<TextChange>> Plan(MethodTarget? method)
    {
        var comments = operation.Option == "--replace-comment";
        var scope = method?.Node ?? source.Root;
        var range = comments ? scope.FullSpan : method?.Body ?? scope.FullSpan;
        var old = operation.Values[0].ReplaceLineEndings(source.Newline);
        var value = operation.Values[^1].ReplaceLineEndings(source.Newline);
        var found = Find(scope, range, old, false);

        if (found is not Result<List<TextSpan>>.Success { Value: var matches })
            return found.PropagateFailure<List<TextChange>>();

        switch (operation.Option)
        {
            case "--before":
            case "--after":
                return Insert(range, matches[0], value);
            case "--between":
                return Between(scope, range, matches[0], value);
        }

        var changes = new List<TextChange>();

        foreach (var match in matches)
        {
            var replacement = value;

            if (method != null && !comments && value.Contains(source.Newline))
                replacement = Rebase(match, value);

            var change = new TextChange(match, replacement);
            changes.Add(change);
        }

        return new Result<List<TextChange>>.Success(changes);
    }

    private Result<List<TextSpan>> Find(SyntaxNode scope, TextSpan range, string literal, bool end)
    {
        var anchor = end ? "end anchor" : "anchor";

        if (string.IsNullOrWhiteSpace(literal))
            return new Result<List<TextSpan>>.Failure($"requires a nonblank {anchor}. Use nearby code.");

        var matches = new List<TextSpan>();
        var found = false;
        var position = range.Start;

        while (position < range.End)
        {
            var start = source.Text.IndexOf(literal, position, range.End - position, StringComparison.Ordinal);

            if (start < 0)
                break;

            found = true;
            position = start + 1;
            var match = new TextSpan(start, literal.Length);

            if (Allowed(scope, match))
                matches.Add(match);
        }

        var total = operation.Option == "--replace-total";
        var count = operation.ExpectedMatches(fileIndex) ?? 1;

        for (var index = 1; index < matches.Count; index++)
        {
            if (matches[index - 1].OverlapsWith(matches[index]))
                return new Result<List<TextSpan>>.Failure($"matched {anchor} more than once with overlapping matches.");
        }

        if (total || matches.Count == count)
            return new Result<List<TextSpan>>.Success(matches);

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

            return new Result<List<TextSpan>>.Failure($"matched {reason} at {first}, {second}. {hint}.");
        }

        if (count > 1)
            return new Result<List<TextSpan>>.Failure($"expected {count} but found {matches.Count}.");

        if (found)
            return new Result<List<TextSpan>>.Failure("found no code match. Check whole literals, comments or string content. Use --replace-comment or include quotes in both arguments.");

        var scopeHint = operation.Selector == null ? "" : " --in excludes the signature.";
        var message = end ? "found no exact end anchor." : "found no exact match." + scopeHint;

        return new Result<List<TextSpan>>.Failure(message);
    }

    private string Position(int offset)
    {
        var line = source.Line(offset);

        return $"{line.LineNumber + 1}:{offset - line.Start + 1}";
    }

    private bool Allowed(SyntaxNode scope, TextSpan span)
    {
        if (operation.Option == "--replace-comment")
        {
            var comment = scope.FindTrivia(span.Start);

            return source.IsComment(comment) && comment.FullSpan.Contains(span);
        }

        if (operation.Selector == null)
            return true;

        // Query only the enclosing method and the exact candidate span
        foreach (var trivia in scope.DescendantTrivia(span))
        {
            if (!trivia.FullSpan.OverlapsWith(span))
                continue;

            if (trivia.IsDirective)
                return false;

            if (source.IsComment(trivia) && !KeepsComment(span, trivia.FullSpan))
                return false;
        }

        foreach (var token in scope.DescendantTokens(span))
        {
            if (!token.Span.OverlapsWith(span))
                continue;

            var interpolationText = token.Parent is CS.InterpolatedStringTextSyntax or VB.InterpolatedStringTextSyntax;
            var format = token.Parent is CS.InterpolationFormatClauseSyntax or VB.InterpolationFormatClauseSyntax;

            if (interpolationText || format || token.Parent is VB.XmlNodeSyntax)
                return false;

            if (!span.Contains(token.Span) && (token.Parent is CS.LiteralExpressionSyntax or VB.LiteralExpressionSyntax
                || char.IsDigit(source.Text[span.Start])))
                return false;
        }

        return true;
    }

    private bool KeepsComment(TextSpan match, TextSpan comment)
    {
        if (operation.Option == "--between" && comment == match)
            return true;

        if (!match.Contains(comment))
            return false;

        var prefix = source.Text[match.Start..comment.Start];

        if (string.IsNullOrWhiteSpace(prefix))
            return false;

        if (operation.Option is not ("--replace" or "--replace-total"))
            return true;

        var anchor = operation.Values[0];
        var replacement = operation.Values[1];

        return replacement.StartsWith(anchor + "\n", StringComparison.Ordinal)
            || replacement.StartsWith(anchor + "\r", StringComparison.Ordinal);
    }

    private string Rebase(TextSpan match, string value)
    {
        var indent = source.Indent(match.Start);

        if (source.Line(match.Start).Start + indent.Length != match.Start || value.EndsWith(source.Newline, StringComparison.Ordinal)
            || value.StartsWith(source.Newline, StringComparison.Ordinal) || source.MultilineData(value))
            return value;

        var lines = value.Split(source.Newline);

        if (lines
            .Skip(1)
            .Where(l => l.Length > 0)
            .All(l => l.StartsWith(indent, StringComparison.Ordinal)))
            return value.TrimStart(' ', '\t');

        return source
            .Block(value, indent)
            .TrimStart(' ', '\t');
    }

    private Result<List<TextChange>> Insert(TextSpan range, TextSpan match, string value)
    {
        if (string.IsNullOrWhiteSpace(value) || source.MultilineData(value))
            return new Result<List<TextChange>>.Failure("requires a snippet without multiline literals. Use --replace.");

        var before = operation.Option == "--before";
        var literal = source.Text[match.Start..match.End];
        var first = match.End - literal.TrimStart().Length;
        var last = match.Start + literal.TrimEnd().Length - 1;
        var line = source.Line(before ? first : last);
        var point = before ? line.Start : line.End;

        if (point < range.Start || point > range.End)
            return new Result<List<TextChange>>.Failure("crosses a method boundary.");

        var indent = source.Indent(line.Start);
        var block = source.Block(value, indent);
        var insertion = before ? block + source.Newline : source.Newline + block;
        var span = new TextSpan(point, 0);
        var change = new TextChange(span, insertion);

        return new Result<List<TextChange>>.Success([change]);
    }

    private Result<List<TextChange>> Between(SyntaxNode scope, TextSpan range, TextSpan left, string value)
    {
        var end = operation.Values[1].ReplaceLineEndings(source.Newline);
        var found = Find(scope, range, end, true);

        if (found is not Result<List<TextSpan>>.Success { Value: var right })
            return found.PropagateFailure<List<TextChange>>();

        if (left.OverlapsWith(right[0]) || left.End > right[0].Start)
            return new Result<List<TextChange>>.Failure("requires ordered, non-overlapping anchors.");

        var leftText = source.Text[left.Start..left.End];

        if (operation.Selector != null && (leftText.StartsWith("//") || leftText.StartsWith('\''))
            && !value.Contains(source.Newline))
            return new Result<List<TextChange>>.Failure("would hide the end anchor inside a comment.");

        var span = TextSpan.FromBounds(left.End, right[0].Start);
        var change = new TextChange(span, value);

        return new Result<List<TextChange>>.Success([change]);
    }
}
