using System.Text;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal class PlanSourceChangesUseCase
{
    public PlannedSourceEdit Execute(EditSourceRequest request)
    {
        var planner = new PlanSourceEditUseCase();
        return planner.Execute(request.SourcePath, source =>
        {
            var result = PlanText(source, request, 0, request.Changes.Count);
            if (result.Error.Length == 0 && result.RemainingSource == source)
            {
                result.Error = "The requested changes leave the source unchanged.";
            }

            return result;
        });
    }

    public string Execute(RefactorProject project, List<EditSourceRequest> requests)
    {
        foreach (var request in requests)
        {
            var error = PlanFile(project, request);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    private static string PlanFile(RefactorProject project, EditSourceRequest request)
    {
        var index = 0;
        while (index < request.Changes.Count)
        {
            var tree = project.Find(request.SourcePath);
            if (tree == null)
            {
                return $"Choose a C# source in the refactoring root. Review '{request.SourcePath}'.";
            }

            var change = request.Changes[index];
            var end = change.RequiresCSharpModel ? index + 1 : EndOfTextChanges(request.Changes, index);
            var error = change.Operation switch
            {
                EditOperation.Rename => LocalRename.Plan(project, tree, change),
                EditOperation.ExtractLines => BlockExtraction.Plan(project, tree, change),
                _ => ApplyTextChanges(project, tree, request, index, end),
            };
            if (error.Length > 0)
            {
                return error;
            }

            index = end;
        }

        return string.Empty;
    }

    private static int EndOfTextChanges(List<SourceChange> changes, int start)
    {
        // Adjacent text edits can leave incomplete syntax between replacements
        var next = changes.FindIndex(start, item => item.RequiresCSharpModel);
        return next < 0 ? changes.Count : next;
    }

    private static string ApplyTextChanges(
        RefactorProject project,
        SyntaxTree tree,
        EditSourceRequest request,
        int start,
        int end)
    {
        var source = tree.GetText().ToString();
        var result = PlanText(source, request, start, end);
        if (result.Error.Length > 0)
        {
            return $"'{request.SourcePath}': {result.Error}";
        }

        var changes = new SourceChanges();
        changes.Replace(tree, result.RemainingSource);
        return project.Change(changes);
    }

    private static SourceEditContent PlanText(string source, EditSourceRequest request, int start, int end)
    {
        var isVisualBasic = request.SourcePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var text = source;
        var newline = FileContent.GetLineBreak(source);
        for (var index = start; index < end; index++)
        {
            var result = ApplyChange(text, request.Changes[index], newline, isVisualBasic);
            if (result.Error.Length > 0)
            {
                return new SourceEditContent { Error = $"Change {index + 1} {result.Error}" };
            }

            text = result.RemainingSource;
        }

        return new SourceEditContent { RemainingSource = text };
    }

    private static SourceEditContent ApplyChange(string text, SourceChange change, string newline, bool isVisualBasic)
    {
        if (change.Operation is EditOperation.Replace or EditOperation.Between or EditOperation.Before or EditOperation.After)
        {
            if (change.Scope.Length == 0)
            {
                return Literal(text, change, newline, (first, second) => Positions(text, first, second));
            }

            var alignLines = change.Operation == EditOperation.Replace
                && change.Text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0
                && (isVisualBasic || !ContainsMultilineString(change.Text));
            SourceEditContent EditBody(string body, int offset, Func<TextSpan, bool> isCode)
            {
                string Locate(int first, int second) => Positions(text, offset + first, offset + second);
                return Literal(body, change, newline, Locate, isCode, alignLines);
            }

            if (isVisualBasic)
            {
                return VisualBasicSource.Scope(text, change.Scope, (body, start) =>
                {
                    var isCode = VisualBasicSource.CodeFilter(body);
                    return EditBody(body, start, isCode);
                });
            }

            return CSharpMethod.Scope(text, change.Scope, EditBody);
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
            EditOperation.Extract => CSharpRefactor.Extract(text, change.Scope, change.Text, newline),
            _ => new SourceEditContent { Error = "Unknown edit operation." },
        };
    }

    private static string Positions(string source, int first, int second)
    {
        var lines = SourceText.From(source).Lines;
        var left = lines.GetLinePosition(first);
        var right = lines.GetLinePosition(second);
        return $"{left.Line + 1}:{left.Character + 1}, {right.Line + 1}:{right.Character + 1}";
    }

    private static SourceEditContent Literal(
        string text,
        SourceChange change,
        string newline,
        Func<int, int, string> locate,
        Func<TextSpan, bool>? isCode = null,
        bool alignLines = false)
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
        if (change.Operation == EditOperation.Replace && (isCode != null || change.ExpectedMatches > 1))
        {
            return ReplaceMatches(text, find, replacement, change.ExpectedMatches, locate, isCode, alignLines);
        }

        var next = text.IndexOf(find, start + 1, StringComparison.Ordinal);
        if (next >= 0)
        {
            return new SourceEditContent { Error = $"matched more than once at {locate(start, next)}. Include more context." };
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

            var nextEnd = text.IndexOf(end, stop + 1, StringComparison.Ordinal);
            if (nextEnd >= 0)
            {
                return new SourceEditContent { Error = $"matched the end anchor more than once at {locate(stop, nextEnd)}. Extend the anchor." };
            }

            var contentStart = start + find.Length;
            if (stop < contentStart)
            {
                return new SourceEditContent { Error = "needs ordered, non-overlapping anchors." };
            }

            var prefix = text.AsSpan(0, contentStart);
            var suffix = text.AsSpan(stop);
            return new SourceEditContent { RemainingSource = string.Concat(prefix, replacement, suffix) };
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

    private static SourceEditContent ReplaceMatches(
        string text,
        string find,
        string replacement,
        int expected,
        Func<int, int, string> locate,
        Func<TextSpan, bool>? isCode,
        bool alignLines)
    {
        var result = new StringBuilder(text.Length);
        var count = 0;
        var copied = 0;
        var index = text.IndexOf(find, StringComparison.Ordinal);
        while (index >= 0)
        {
            var match = new TextSpan(index, find.Length);
            index = text.IndexOf(find, index + 1, StringComparison.Ordinal);
            if (isCode != null && !isCode(match))
            {
                continue;
            }

            if (count == expected)
            {
                var message = expected == 1 ? "matched more than once" : $"found more than {expected} matches";
                var matches = locate(copied - find.Length, match.Start);
                return new SourceEditContent { Error = $"{message} at {matches}. Include more context." };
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

        if (count == 0 && isCode != null)
        {
            return new SourceEditContent { Error = "matched only comments or string contents. No code changed." };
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
}
