using System.Text;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.EditSource;

internal class LiteralEdits(string newline, bool isVisualBasic, EditedTree? file)
{
    private const string ReplacementHint = "Extend the search with nearby text and keep it unchanged in the replacement.";

    private readonly MethodBody _body = new(isVisualBasic, file);

    public SourceEditContent Apply(string text, SourceChange change)
    {
        if (change.Operation == EditOperation.ReplaceComment)
        {
            return ReplaceComment(text, change);
        }

        if (UnsafeInsertion(change))
        {
            return new SourceEditContent { Error = "Use --replace to preserve multiline literal data." };
        }

        if (change.Scope.Length == 0)
        {
            return ApplyToText(text, change, newline, (first, second) => Positions(text, first, second));
        }

        return _body.Edit(text, change.Scope,
            (body, offset, method) => ApplyInBody(text, change, method, body, offset),
            updated => VerifyAnchors(updated, change));
    }

    internal bool UnsafeInsertion(SourceChange change)
    {
        return change.Operation is EditOperation.Before or EditOperation.After && ContainsMultilineData(change.Text);
    }

    internal string? VerifyAnchors(SyntaxNode updated, SourceChange change)
    {
        if (change.Operation != EditOperation.Between)
        {
            return null;
        }

        // Losing a line break after // can turn the closing anchor into comment text
        var left = change.Find.ReplaceLineEndings(newline);
        var middle = change.Text.ReplaceLineEndings(newline);
        var right = change.End.ReplaceLineEndings(newline);
        var pair = string.Concat(left, middle, right);
        var span = MethodBody.GetSpan(updated);
        var source = updated.SyntaxTree.GetText();
        var body = source.ToString(span);
        var position = FindAnchor(body, pair, 0, Accept);
        return position >= 0 ? null : "The change would hide a --between anchor. Preserve line breaks and comment boundaries.";

        bool Accept(TextSpan match)
        {
            var start = new TextSpan(span.Start + match.Start, left.Length);
            var end = new TextSpan(span.Start + match.End - right.Length, right.Length);
            return (IsCommentAnchor(updated, start) || IsCode(updated, start))
                && (IsCommentAnchor(updated, end) || IsCode(updated, end));
        }
    }

    internal SourceEditContent ApplyInBody(
        string text,
        SourceChange change,
        SyntaxNode method,
        string body,
        int offset)
    {
        var alignLines = change.Operation == EditOperation.Replace
            && change.Text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0
            && !ContainsMultilineData(change.Text);
        return ApplyToText(body, change, newline, Locate, Accept, alignLines);

        string Locate(int first, int second) => Positions(text, offset + first, offset + second);

        bool Accept(TextSpan match)
        {
            var location = new TextSpan(offset + match.Start, match.Length);
            // Preserve explicit comment anchors such as --between /*start*/ /*end*/
            if (change.Operation != EditOperation.Replace && IsCommentAnchor(method, location))
            {
                return true;
            }

            return IsCode(method, location) || KeepsTrailingComment(method, location, change);
        }
    }

    private bool ContainsMultilineData(string text)
    {
        if (text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) < 0)
        {
            return false;
        }

        return isVisualBasic ? VisualBasicMethod.ContainsMultilineLiteral(text) : ContainsMultilineString(text);
    }

    private static bool IsCommentAnchor(SyntaxNode method, TextSpan location)
    {
        var trivia = method.FindTrivia(location.Start);
        return trivia.Span == location && SourceComments.IsComment(trivia);
    }

    private static bool KeepsTrailingComment(SyntaxNode method, TextSpan span, SourceChange change)
    {
        // A line insertion can repeat its anchor in a replacement. Never discard or rewrite the comment.
        if (change.Operation == EditOperation.Replace)
        {
            if (!change.Text.StartsWith(change.Find, StringComparison.Ordinal) || change.Text.Length <= change.Find.Length
                || change.Text[change.Find.Length] is not ('\r' or '\n'))
            {
                return false;
            }
        }
        else if (change.Operation is not (EditOperation.Before or EditOperation.After))
        {
            return false;
        }

        var comment = method.FindTrivia(span.End - 1);
        if (comment.Span.End != span.End || comment.SpanStart <= span.Start
            || !comment.IsKind(SyntaxKind.SingleLineCommentTrivia) && !comment.IsKind(VB.SyntaxKind.CommentTrivia))
        {
            return false;
        }

        var code = TextSpan.FromBounds(span.Start, comment.SpanStart);
        var text = method.SyntaxTree.GetText();
        var prefix = text.ToString(code);
        if (string.IsNullOrWhiteSpace(prefix) || prefix.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0)
        {
            return false;
        }

        return IsCode(method, code);
    }

    private static bool IsCode(SyntaxNode method, TextSpan span)
    {
        // Most edits replace a complete identifier or literal
        var first = method.FindToken(span.Start);
        if (first.Span == span)
        {
            return !IsEmbeddedText(first);
        }

        if (method.DescendantTrivia(span).Any(trivia => span.OverlapsWith(trivia.Span)
            && (trivia.IsDirective || SourceComments.IsComment(trivia))))
        {
            return false;
        }

        // A quoted literal or number can be replaced as a unit. Its contents alone are not code.
        foreach (var token in method.DescendantTokens(span))
        {
            if (!span.OverlapsWith(token.Span))
            {
                continue;
            }

            if (IsEmbeddedText(token))
            {
                return false;
            }

            if (span.Contains(token.Span))
            {
                continue;
            }

            if (token.Parent is LiteralExpressionSyntax or VB.Syntax.LiteralExpressionSyntax)
            {
                return false;
            }

            // A number at the edge of the search must not match digits inside an identifier
            var source = method.SyntaxTree.GetText();
            if (token.SpanStart < span.Start && char.IsDigit(source[span.Start])
                || token.Span.End > span.End && char.IsDigit(source[span.End - 1]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsEmbeddedText(SyntaxToken token)
    {
        return token.IsKind(SyntaxKind.InterpolatedStringTextToken)
            || (VB.SyntaxKind)token.RawKind == VB.SyntaxKind.InterpolatedStringTextToken
            || token.Parent is VB.Syntax.XmlNodeSyntax;
    }

    private static string Positions(string source, int first, int second)
    {
        var lines = SourceText.From(source).Lines;
        var left = lines.GetLinePosition(first);
        var right = lines.GetLinePosition(second);
        return $"{left.Line + 1}:{left.Character + 1}, {right.Line + 1}:{right.Character + 1}";
    }

    private static SourceEditContent ApplyToText(
        string text,
        SourceChange change,
        string newline,
        Func<int, int, string> locate,
        Func<TextSpan, bool>? acceptMatch = null,
        bool alignLines = false)
    {
        var find = change.Find.ReplaceLineEndings(newline);
        if (string.IsNullOrWhiteSpace(find))
        {
            return new SourceEditContent
            {
                Error = "needs nonblank search text. Include nearby code in the search. With --replace, keep it in both arguments.",
            };
        }

        var anchorFilter = change.Operation is EditOperation.Before or EditOperation.After or EditOperation.Between
            ? acceptMatch : null;
        var start = FindAnchor(text, find, 0, anchorFilter);
        if (start < 0 && change.Total != null)
        {
            change.MatchedCount = 0;
            return new SourceEditContent { RemainingSource = text };
        }

        if (start < 0)
        {
            var scope = change.Operation switch
            {
                EditOperation.ReplaceComment => " in comments",
                _ when change.Scope.Length > 0 => " in the method body (--in excludes the signature)",
                _ => string.Empty,
            };
            return new SourceEditContent { Error = $"found no exact match{scope}." };
        }

        var replacement = change.Text.ReplaceLineEndings(newline);
        if (change.Operation == EditOperation.ReplaceComment ||
            change.Operation == EditOperation.Replace && (acceptMatch != null || change.ExpectedMatches > 1 || change.Total != null))
        {
            return ReplaceMatches(text, find, replacement, change, locate, acceptMatch, alignLines);
        }

        var next = FindAnchor(text, find, start + 1, anchorFilter);
        if (next >= 0)
        {
            var hint = change.Operation switch
            {
                EditOperation.Before => "Extend the anchor with following text.",
                EditOperation.After => "Extend the anchor with preceding text.",
                EditOperation.Between => "Extend the start anchor with preceding text.",
                _ => ReplacementHint,
            };
            var positions = locate(start, next);
            return new SourceEditContent { Error = $"matched more than once at {positions}. {hint}" };
        }

        if (change.Operation == EditOperation.Between)
        {
            var contentStart = start + find.Length;
            var end = change.End.ReplaceLineEndings(newline);
            return ReplaceBetween(text, contentStart, end, replacement, locate, anchorFilter);
        }

        if (change.Operation == EditOperation.Replace)
        {
            var prefix = text.AsSpan(0, start);
            var suffix = text.AsSpan(start + find.Length);
            return new SourceEditContent { RemainingSource = string.Concat(prefix, replacement, suffix) };
        }

        if (replacement.Length == 0)
        {
            return new SourceEditContent { Error = "needs text to insert." };
        }

        // Match the full anchor, but ignore surrounding whitespace when choosing the adjacent line
        var anchor = find.AsSpan();
        var offset = change.Operation == EditOperation.Before
            ? anchor.Length - anchor.TrimStart().Length
            : anchor.TrimEnd().Length - 1;
        return new SourceEditContent { RemainingSource = InsertLines(text, start + offset, change.Operation, replacement, newline) };
    }

    private static int FindAnchor(string text, string anchor, int start, Func<TextSpan, bool>? acceptMatch)
    {
        var index = text.IndexOf(anchor, start, StringComparison.Ordinal);
        while (index >= 0 && acceptMatch != null)
        {
            var span = new TextSpan(index, anchor.Length);
            if (acceptMatch(span))
            {
                break;
            }

            index = text.IndexOf(anchor, index + 1, StringComparison.Ordinal);
        }

        return index;
    }

    private static SourceEditContent ReplaceBetween(
        string text,
        int contentStart,
        string end,
        string replacement,
        Func<int, int, string> locate,
        Func<TextSpan, bool>? acceptMatch)
    {
        if (string.IsNullOrWhiteSpace(end))
        {
            return new SourceEditContent { Error = "needs a nonblank end anchor. Use nearby code to mark the end." };
        }

        var stop = FindAnchor(text, end, 0, acceptMatch);
        if (stop < 0)
        {
            return new SourceEditContent { Error = "found no exact end anchor. Check the literal and retry." };
        }

        var nextEnd = FindAnchor(text, end, stop + 1, acceptMatch);
        if (nextEnd >= 0)
        {
            var positions = locate(stop, nextEnd);
            return new SourceEditContent { Error = $"matched the end anchor more than once at {positions}. Extend the end anchor with following text." };
        }

        if (stop < contentStart)
        {
            return new SourceEditContent { Error = "needs ordered, non-overlapping anchors." };
        }

        var prefix = text.AsSpan(0, contentStart);
        var suffix = text.AsSpan(stop);
        return new SourceEditContent { RemainingSource = string.Concat(prefix, replacement, suffix) };
    }

    private static SourceEditContent ReplaceMatches(
        string text,
        string find,
        string replacement,
        SourceChange change,
        Func<int, int, string> locate,
        Func<TextSpan, bool>? acceptMatch,
        bool alignLines)
    {
        var expected = change.ExpectedMatches;
        var result = new StringBuilder(text.Length);
        var count = 0;
        var copied = 0;
        var index = text.IndexOf(find, StringComparison.Ordinal);
        while (index >= 0)
        {
            var match = new TextSpan(index, find.Length);
            index = text.IndexOf(find, index + 1, StringComparison.Ordinal);
            if (acceptMatch != null && !acceptMatch(match))
            {
                continue;
            }

            if (change.Total == null && count == expected)
            {
                var message = expected == 1 ? "matched more than once" : $"found more than {expected} matches";
                var matches = locate(copied - find.Length, match.Start);
                return new SourceEditContent { Error = $"{message} at {matches}. {ReplacementHint}" };
            }

            if (match.Start < copied)
            {
                return new SourceEditContent { Error = "found overlapping matches. Include more context." };
            }

            var block = alignLines ? AlignReplacement(text, match.Start, replacement) : replacement;
            result.Append(text, copied, match.Start - copied).Append(block);
            copied = match.End;
            count++;
        }

        if (count == 0 && change.Operation == EditOperation.ReplaceComment)
        {
            return new SourceEditContent { Error = "found no exact match in the selected comments." };
        }

        if (count == 0 && acceptMatch != null)
        {
            return new SourceEditContent
            {
                Error = "found no code match. Match whole literals. For comments or string contents, "
                    + "use --replace-comment or include quotes in both arguments.",
            };
        }

        if (change.Total == null && count != expected)
        {
            return new SourceEditContent { Error = $"expected {expected} matches but found {count}." };
        }

        if (change.Total != null)
        {
            change.MatchedCount = count;
        }

        var tail = text.AsSpan(copied);
        result.Append(tail);
        return new SourceEditContent { RemainingSource = result.ToString() };
    }

    private static bool ContainsMultilineString(string replacement)
    {
        return replacement.Contains('"') && SyntaxFactory.ParseTokens(replacement)
            .Any(token => token.Text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0
                || token.LeadingTrivia.Any(SyntaxKind.DisabledTextTrivia));
    }

    private static string AlignReplacement(string text, int start, string replacement)
    {
        var lineStart = text.AsSpan(0, start).LastIndexOfAny(FileContent.LineBreakCharacters) + 1;
        var prefix = text.AsSpan(lineStart, start - lineStart);
        if (prefix.IsEmpty || !prefix.IsWhiteSpace() || char.IsWhiteSpace(text[start]))
        {
            return replacement;
        }

        var indent = prefix.ToString();
        var newline = FileContent.GetLineBreak(replacement);
        return SourceIndentation.AlignContinuations(replacement, indent, newline);
    }

    private static string InsertLines(
        string text,
        int start,
        EditOperation operation,
        string replacement,
        string newline)
    {
        // Insert beside the entire line, even when the anchor only names part of it
        var lineStart = text.AsSpan(0, start).LastIndexOfAny(FileContent.LineBreakCharacters) + 1;
        var indentEnd = lineStart;
        while (indentEnd < text.Length && text[indentEnd] is ' ' or '\t')
        {
            indentEnd++;
        }

        var indent = text[lineStart..indentEnd];
        var snippet = SourceIndentation.RelativeSnippet(replacement, newline, keepTrailingBlankLines: true);
        var block = SourceIndentation.Apply(snippet, indent, newline);
        if (operation == EditOperation.Before)
        {
            return text.Insert(lineStart, block + newline);
        }

        var breakOffset = text.AsSpan(start).IndexOfAny(FileContent.LineBreakCharacters);
        if (breakOffset < 0)
        {
            return text + newline + block;
        }

        var lineEnd = start + breakOffset;
        var breakLength = text.AsSpan(lineEnd).StartsWith("\r\n") ? 2 : 1;
        return text.Insert(lineEnd + breakLength, block + newline);
    }

    private SourceEditContent ReplaceComment(string text, SourceChange change)
    {
        var selection = SourceComments.Select(text, change.Scope, isVisualBasic);
        if (selection.Node is not { } scope)
        {
            return new SourceEditContent { Error = selection.Error };
        }

        var result = ApplyInComments(text, change, scope, text, 0);
        if (result.Error.Length > 0)
        {
            return result;
        }

        result.Error = SourceComments.ValidateUpdate(scope, result.RemainingSource);
        return result;
    }

    internal SourceEditContent ApplyInComments(
        string source,
        SourceChange change,
        SyntaxNode scope,
        string text,
        int offset)
    {
        string Locate(int first, int second) => Positions(source, offset + first, offset + second);

        bool Accept(TextSpan match)
        {
            var location = new TextSpan(offset + match.Start, match.Length);
            return SourceComments.Contains(scope, location);
        }

        return ApplyToText(text, change, newline, Locate, Accept);
    }
}
