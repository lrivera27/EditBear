using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class PlanSourceChangesUseCase
{
    private const string LineBreakCharacters = "\r\n\u0085\u2028\u2029";

    public PlannedSourceEdit Execute(EditSourceRequest request)
    {
        var isVisualBasic = request.SourcePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var planner = new PlanSourceEditUseCase();
        return planner.Execute(request.SourcePath, source => Plan(source, request.Changes, isVisualBasic));
    }

    private static SourceEditContent Plan(string source, IReadOnlyList<SourceChange> changes, bool isVisualBasic)
    {
        var text = source;
        var newline = GetLineBreak(source);
        for (var index = 0; index < changes.Count; index++)
        {
            var result = ApplyChange(text, changes[index], newline, isVisualBasic);
            if (result.Error.Length > 0)
            {
                return new SourceEditContent { Error = $"Change {index + 1} {result.Error}" };
            }

            text = result.RemainingSource;
        }

        return text == source
            ? new SourceEditContent { Error = "The requested changes leave the source unchanged." }
            : new SourceEditContent { RemainingSource = text };
    }

    private static SourceEditContent ApplyChange(string text, SourceChange change, string newline, bool isVisualBasic)
    {
        if (change.Operation is EditOperation.Replace or EditOperation.Between or EditOperation.Before or EditOperation.After)
        {
            if (change.Scope.Length == 0)
            {
                return Literal(text, change, newline);
            }

            SourceEditContent EditBody(string body) => Literal(body, change, newline);
            return isVisualBasic
                ? VisualBasicSource.Scope(text, change.Scope, EditBody)
                : CSharpMethod.Scope(text, change.Scope, EditBody);
        }

        if (isVisualBasic)
        {
            return change.Operation switch
            {
                EditOperation.Body => VisualBasicSource.ReplaceBody(text, change.Find, change.Text, newline),
                EditOperation.AddMethod => VisualBasicSource.Add(text, change.Text, newline),
                EditOperation.Properties => VisualBasicSource.Properties(text, change.Properties, newline),
                EditOperation.AddDependency => VisualBasicSource.AddDependency(text, change.Text, newline),
                EditOperation.Rename or EditOperation.Extract => VisualBasicRefactor.Execute(text, change, newline),
                _ => new SourceEditContent { Error = "Unknown edit operation." },
            };
        }

        return change.Operation switch
        {
            EditOperation.Body => CSharpMethod.ReplaceBody(text, change.Find, change.Text, newline),
            EditOperation.AddMethod => CSharpMembers.Add(text, change.Text, newline),
            EditOperation.Properties => CSharpMembers.Properties(text, change.Properties, newline),
            EditOperation.AddDependency => CSharpMembers.AddDependency(text, change.Text, newline),
            EditOperation.Rename => CSharpRefactor.Rename(text, change.Scope, change.Find, change.Text),
            EditOperation.Extract => CSharpRefactor.Extract(text, change.Scope, change.Text, newline),
            _ => new SourceEditContent { Error = "Unknown edit operation." },
        };
    }

    private static SourceEditContent Literal(string text, SourceChange change, string newline)
    {
        var find = change.Find.ReplaceLineEndings(newline);
        if (string.IsNullOrWhiteSpace(find))
        {
            return new SourceEditContent { Error = "needs nonblank search text." };
        }

        var start = text.IndexOf(find, StringComparison.Ordinal);
        if (start < 0)
        {
            var scope = change.Scope.Length == 0 ? string.Empty : " in the method body (--in excludes the signature)";
            return new SourceEditContent { Error = $"found no exact match{scope}." };
        }

        var replacement = change.Text.ReplaceLineEndings(newline);
        if (change.Operation == EditOperation.Replace && change.ExpectedMatches > 1)
        {
            var error = ValidateMatchCount(text, find, start, change.ExpectedMatches);
            if (error.Length > 0)
            {
                return new SourceEditContent { Error = error };
            }

            return new SourceEditContent { RemainingSource = text.Replace(find, replacement, StringComparison.Ordinal) };
        }

        if (text.IndexOf(find, start + 1, StringComparison.Ordinal) >= 0)
        {
            return new SourceEditContent { Error = "matched more than once. Include more context." };
        }

        if (change.Operation == EditOperation.Between)
        {
            var end = change.End.ReplaceLineEndings(newline);
            if (string.IsNullOrWhiteSpace(end))
            {
                return new SourceEditContent { Error = "needs a nonblank end anchor." };
            }

            var stop = text.IndexOf(end, StringComparison.Ordinal);
            if (stop < 0)
            {
                return new SourceEditContent { Error = "found no exact end anchor. Check the literal and retry." };
            }

            if (text.IndexOf(end, stop + 1, StringComparison.Ordinal) >= 0)
            {
                return new SourceEditContent { Error = "matched the end anchor more than once. Retry with a longer, unique anchor." };
            }

            var contentStart = start + find.Length;
            if (stop < contentStart)
            {
                return new SourceEditContent { Error = "needs ordered, non-overlapping anchors." };
            }

            return new SourceEditContent { RemainingSource = string.Concat(text.AsSpan(0, contentStart), replacement, text.AsSpan(stop)) };
        }

        if (change.Operation == EditOperation.Replace)
        {
            return new SourceEditContent { RemainingSource = string.Concat(text.AsSpan(0, start), replacement, text.AsSpan(start + find.Length)) };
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

    internal static string GetLineBreak(string source)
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
