using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class PlanSourceChangesUseCase
{
    private const string LineBreakCharacters = "\r\n\u0085\u2028\u2029";

    public PlannedSourceEdit Execute(EditSourceRequest request)
    {
        if (!request.SourcePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            && request.Changes.Any(change => change.Operation == EditOperation.Body))
        {
            return new PlannedSourceEdit { Error = $"'{request.SourcePath}': --body requires a C# file." };
        }

        var planner = new PlanSourceEditUseCase();
        return planner.Execute(request.SourcePath, source => Plan(source, request.Changes));
    }

    private static SourceEditContent Plan(string source, IReadOnlyList<SourceChange> changes)
    {
        var text = source;
        var newline = GetLineBreak(source);
        for (var index = 0; index < changes.Count; index++)
        {
            var change = changes[index];
            var number = index + 1;
            if (change.Operation == EditOperation.Body)
            {
                var result = CSharpMethod.ReplaceBody(text, change.Find, change.Text, newline);
                if (result.Error.Length > 0)
                {
                    return new SourceEditContent { Error = $"Change {number} {result.Error}" };
                }

                text = result.RemainingSource;
                continue;
            }

            var find = change.Find.ReplaceLineEndings(newline);
            if (string.IsNullOrWhiteSpace(find))
            {
                return new SourceEditContent { Error = $"Change {number} needs nonblank search text." };
            }

            var start = text.IndexOf(find, StringComparison.Ordinal);
            if (start < 0)
            {
                return new SourceEditContent { Error = $"Change {number} found no exact match." };
            }

            var replacement = change.Text.ReplaceLineEndings(newline);
            if (change.Operation == EditOperation.Replace && change.ExpectedMatches > 1)
            {
                var error = ValidateMatchCount(text, find, start, change.ExpectedMatches);
                if (error.Length > 0)
                {
                    return new SourceEditContent { Error = $"Change {number} {error}" };
                }

                text = text.Replace(find, replacement, StringComparison.Ordinal);
                continue;
            }

            if (text.IndexOf(find, start + 1, StringComparison.Ordinal) >= 0)
            {
                return new SourceEditContent { Error = $"Change {number} matched more than once. Include more context." };
            }

            if (change.Operation == EditOperation.Between)
            {
                var end = change.End.ReplaceLineEndings(newline);
                if (string.IsNullOrWhiteSpace(end))
                {
                    return new SourceEditContent { Error = $"Change {number} needs a nonblank end anchor." };
                }

                var stop = text.IndexOf(end, StringComparison.Ordinal);
                if (stop < 0)
                {
                    return new SourceEditContent { Error = $"Change {number} found no exact end anchor. Check the literal and retry." };
                }

                if (text.IndexOf(end, stop + 1, StringComparison.Ordinal) >= 0)
                {
                    return new SourceEditContent { Error = $"Change {number} matched the end anchor more than once. Retry with a longer, unique anchor." };
                }

                var contentStart = start + find.Length;
                if (stop < contentStart)
                {
                    return new SourceEditContent { Error = $"Change {number} needs ordered, non-overlapping anchors." };
                }

                text = string.Concat(text.AsSpan(0, contentStart), replacement, text.AsSpan(stop));
                continue;
            }

            if (change.Operation == EditOperation.Replace)
            {
                text = string.Concat(text.AsSpan(0, start), replacement, text.AsSpan(start + find.Length));
                continue;
            }

            if (find.Contains(newline) || replacement.Length == 0)
            {
                return new SourceEditContent { Error = $"Change {number} needs a single-line anchor and text to insert." };
            }

            text = InsertLines(text, start, change.Operation, replacement, newline);
        }

        if (text == source)
        {
            return new SourceEditContent { Error = "The requested changes leave the source unchanged." };
        }

        return new SourceEditContent { RemainingSource = text };
    }

    private static string ValidateMatchCount(string text, string find, int start, int expected)
    {
        var previous = start;
        for (var count = 1; count < expected; count++)
        {
            var next = text.IndexOf(find, previous + 1, StringComparison.Ordinal);
            if (next < 0)
            {
                return $"expected {expected} matches but found {count}.";
            }

            if (next < previous + find.Length)
            {
                return "found overlapping matches. Include more context.";
            }

            previous = next;
        }

        return text.IndexOf(find, previous + 1, StringComparison.Ordinal) < 0
            ? string.Empty
            : $"found more than {expected} matches.";
    }

    private static string GetLineBreak(string source)
    {
        var firstBreak = source.AsSpan().IndexOfAny(LineBreakCharacters);
        if (firstBreak < 0 || source[firstBreak] == '\n')
        {
            return "\n";
        }

        return source.AsSpan(firstBreak).StartsWith("\r\n") ? "\r\n" : source[firstBreak].ToString();
    }

    private static string InsertLines(
        string text,
        int start,
        EditOperation operation,
        string replacement,
        string newline)
    {
        // Insert beside the entire line, even when the anchor only names part of it
        var lineStart = text.AsSpan(0, start).LastIndexOfAny(LineBreakCharacters) + 1;
        var indentEnd = lineStart;
        while (indentEnd < text.Length && text[indentEnd] is ' ' or '\t')
        {
            indentEnd++;
        }

        var indent = text[lineStart..indentEnd];
        var block = indent + replacement.Replace(newline, newline + indent);
        if (operation == EditOperation.Before)
        {
            return text.Insert(lineStart, block + newline);
        }

        var breakOffset = text.AsSpan(start).IndexOfAny(LineBreakCharacters);
        if (breakOffset < 0)
        {
            return text + newline + block;
        }

        var lineEnd = start + breakOffset;
        var breakLength = text.AsSpan(lineEnd).StartsWith("\r\n") ? 2 : 1;
        return text.Insert(lineEnd + breakLength, block + newline);
    }
}
