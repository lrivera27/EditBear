using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.EditSource;

internal static class ChangedFormatting
{
    public static string Check(PlannedSourceEdit plan)
    {
        var original = FileContent.Decode(plan.OriginalBytes, plan.Encoding);
        var basic = plan.SourcePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var before = SourceComments.Parse(original, basic);
        var after = SourceComments.Parse(plan.Content.RemainingSource, basic);
        var lines = after.GetText().Lines;
        var changed = ChangedPrefixes(before, after, lines);
        var root = after.GetRoot();
        var gap = DocumentationGap(root, lines, changed);
        if (gap >= 0)
        {
            var marker = basic ? "'''" : "///";
            return Failure(plan, gap, $"Bare blank line inside XML documentation. Keep the {marker} marker.");
        }

        foreach (var block in root.DescendantNodes().OfType<BlockSyntax>())
        {
            var error = CheckBlock(plan, block, lines, changed);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    // Syntax changes use original positions. Keep disjoint edits separate in the final text.
    private static HashSet<int> ChangedPrefixes(SyntaxTree before, SyntaxTree after, TextLineCollection lines)
    {
        var changed = new HashSet<int>();
        var original = before.GetText().Lines;
        var offset = 0;
        foreach (var change in after.GetChanges(before))
        {
            var start = change.Span.Start + offset;
            var length = change.NewText?.Length ?? 0;
            var oldFirst = original.GetLineFromPosition(change.Span.Start).LineNumber;
            var oldLast = original.GetLineFromPosition(change.Span.End).LineNumber;
            var first = lines.GetLineFromPosition(start).LineNumber;
            var last = lines.GetLineFromPosition(start + length).LineNumber;

            // A syntax change can include unchanged indentation or several lines of one comment
            while (first <= last && oldFirst <= oldLast && SamePrefix(original[oldFirst], lines[first]))
            {
                oldFirst++;
                first++;
            }

            while (first <= last && oldFirst <= oldLast && SamePrefix(original[oldLast], lines[last]))
            {
                oldLast--;
                last--;
            }

            for (var index = first; index <= last; index++)
            {
                changed.Add(index);
            }

            offset += length - change.Span.Length;
        }

        return changed;
    }

    private static bool SamePrefix(TextLine before, TextLine after)
    {
        var left = SourceIndentation.Leading(before);
        var right = SourceIndentation.Leading(after);
        return left == right && (left.Length == before.Span.Length) == (right.Length == after.Span.Length);
    }

    private static int DocumentationGap(SyntaxNode root, TextLineCollection lines, HashSet<int> changed)
    {
        var previous = -1;
        foreach (var trivia in root.DescendantTrivia())
        {
            var documentation = trivia.Language == LanguageNames.VisualBasic
                ? (VB.SyntaxKind)trivia.RawKind == VB.SyntaxKind.DocumentationCommentTrivia
                : trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia);
            if (!documentation)
            {
                continue;
            }

            var first = lines.GetLineFromPosition(trivia.FullSpan.Start).LineNumber;
            if (previous >= 0 && first > previous + 1)
            {
                var gap = Enumerable.Range(previous + 1, first - previous - 1);
                if (gap.All(index => string.IsNullOrWhiteSpace(lines[index].ToString())) && gap.Any(changed.Contains))
                {
                    return previous + 1;
                }
            }

            previous = lines.GetLineFromPosition(trivia.FullSpan.End - 1).LineNumber;
        }

        return -1;
    }

    private static string CheckBlock(PlannedSourceEdit plan, BlockSyntax block, TextLineCollection lines, HashSet<int> changed)
    {
        if (block.Statements.Count == 0 || block.ContainsDirectives || block.ContainsDiagnostics)
        {
            return string.Empty;
        }

        var opening = lines.GetLineFromPosition(block.OpenBraceToken.SpanStart).LineNumber;
        var closing = lines.GetLineFromPosition(block.CloseBraceToken.SpanStart).LineNumber;
        if (closing > opening + 2)
        {
            foreach (var index in new[] { opening + 1, closing - 1 })
            {
                if (changed.Contains(index) && string.IsNullOrWhiteSpace(lines[index].ToString())
                    && block.FindTrivia(lines[index].End).IsKind(SyntaxKind.EndOfLineTrivia))
                {
                    return Failure(plan, index, "Extra blank line at a C# block boundary.");
                }
            }
        }

        // Infer indentation only from unchanged statements that agree within this same block
        var statements = new List<TextLine>();
        foreach (var statement in block.Statements)
        {
            var line = lines.GetLineFromPosition(statement.SpanStart);
            var indent = SourceIndentation.Leading(line);
            if (statement is not LabeledStatementSyntax && statement.SpanStart == line.Start + indent.Length)
            {
                statements.Add(line);
            }
        }

        var indents = statements.Where(line => !changed.Contains(line.LineNumber))
            .Select(SourceIndentation.Leading).Distinct().Take(2).ToList();
        if (indents is not [var expected] || expected.Length == 0)
        {
            return string.Empty;
        }

        foreach (var line in statements.Where(line => changed.Contains(line.LineNumber)))
        {
            var indent = SourceIndentation.Leading(line);
            if (indent.Length > expected.Length && indent.StartsWith(expected, StringComparison.Ordinal))
            {
                return Failure(plan, line.LineNumber, "Statement indented beyond its C# block siblings.");
            }
        }

        return string.Empty;
    }

    private static string Failure(PlannedSourceEdit plan, int line, string reason)
    {
        return $"Formatting check failed at {plan.SourcePath}({line + 1}). {reason} No files written.";
    }
}
