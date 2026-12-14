using System.Text;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal class LiteralEdits(string newline, bool isVisualBasic)
{
    private const string ReplacementHint = "Extend the search with nearby text and keep it unchanged in the replacement.";

    private readonly CSharpMethod _methods = new();

    public SourceEditContent Apply(string text, SourceChange change)
    {
        if (change.Operation == EditOperation.ReplaceComment)
        {
            return ReplaceComment(text, change);
        }

        if (change.Scope.Length == 0)
        {
            return ApplyToText(text, change, newline, (first, second) => Positions(text, first, second));
        }

        var alignLines = change.Operation == EditOperation.Replace
            && change.Text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0
            && (isVisualBasic || !ContainsMultilineString(change.Text));

        SourceEditContent EditBody(string body, int offset, Func<TextSpan, bool> isCode)
        {
            string Locate(int first, int second) => Positions(text, offset + first, offset + second);
            return ApplyToText(body, change, newline, Locate, isCode, alignLines);
        }

        if (isVisualBasic)
        {
            return VisualBasicSource.Scope(text, change.Scope, (body, start) =>
            {
                var isCode = VisualBasicSource.CodeFilter(body);
                return EditBody(body, start, isCode);
            });
        }

        return _methods.Scope(text, change.Scope, EditBody);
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

        var start = text.IndexOf(find, StringComparison.Ordinal);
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
            change.Operation == EditOperation.Replace && (acceptMatch != null || change.ExpectedMatches > 1))
        {
            return ReplaceMatches(text, find, replacement, change, locate, acceptMatch, alignLines);
        }

        var next = text.IndexOf(find, start + 1, StringComparison.Ordinal);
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
            return ReplaceBetween(text, contentStart, end, replacement, locate);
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

    private static SourceEditContent ReplaceBetween(
        string text,
        int contentStart,
        string end,
        string replacement,
        Func<int, int, string> locate)
    {
        if (string.IsNullOrWhiteSpace(end))
        {
            return new SourceEditContent { Error = "needs a nonblank end anchor. Use nearby code to mark the end." };
        }

        var stop = text.IndexOf(end, StringComparison.Ordinal);
        if (stop < 0)
        {
            return new SourceEditContent { Error = "found no exact end anchor. Check the literal and retry." };
        }

        var nextEnd = text.IndexOf(end, stop + 1, StringComparison.Ordinal);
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

            if (count == expected)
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
                Error = "matched only comments or string contents. Use --replace-comment for comments. For a plain string, include the quotes in both arguments.",
            };
        }

        if (count != expected)
        {
            return new SourceEditContent { Error = $"expected {expected} matches but found {count}." };
        }

        var tail = text.AsSpan(copied);
        result.Append(tail);
        return new SourceEditContent { RemainingSource = result.ToString() };
    }

    private static bool ContainsMultilineString(string replacement)
    {
        return replacement.Contains('"') && SyntaxFactory.ParseTokens(replacement)
            .Any(token => token.Text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0);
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
        var block = SourceIndentation.Apply(replacement, indent, newline);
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

        string Locate(int first, int second) => Positions(text, first, second);
        var result = ApplyToText(text, change, newline, Locate, match => SourceComments.Contains(scope, match));
        if (result.Error.Length > 0)
        {
            return result;
        }

        result.Error = SourceComments.ValidateUpdate(scope, result.RemainingSource);
        return result;
    }
}
