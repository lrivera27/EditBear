using EditBear.Writing;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Editing;

public class FormattingCheck
{
    public string? Validate(List<SourceChange> changes)
    {
        foreach (var change in changes)
        {
            var original = new EditSource(change.Path, change.Original ?? "");
            var current = new EditSource(change.Path, change.Text);
            var issues = Issues(original).Select(i => i.Split(": ", 2).Last()).ToList();
            foreach (var issue in Issues(current))
            {
                if (!issues.Remove(issue.Split(": ", 2).Last()))
                {
                    return issue;
                }
            }
        }

        return null;
    }

    private IEnumerable<string> Issues(EditSource source)
    {
        var marker = source.Basic ? "'''" : "///";
        var docs = source.Comments.Where(c => c.ToFullString().StartsWith(marker)).ToList();
        foreach (var pair in docs.Zip(docs.Skip(1), (a, b) => new { First = a, Second = b }))
        {
            var last = source.Line(pair.First.FullSpan.End - 1);
            var next = source.Line(pair.Second.FullSpan.Start);
            if (next.LineNumber > last.LineNumber + 1 && string.IsNullOrWhiteSpace(source.Text[last.End..next.Start]))
            {
                yield return $"{source.Path}({last.LineNumber + 2}): Keep the {marker} marker.";
            }
        }

        foreach (var block in source.Root.DescendantNodes().OfType<BlockSyntax>().Where(b => b.Statements.Count > 0))
        {
            var first = block.Statements.First().SpanStart;
            var last = block.Statements.Last().Span.End;
            var line = source.Line(first).LineNumber + 1;
            if (source.Line(block.OpenBraceToken.SpanStart).LineNumber + 2 < line
                || source.Line(block.CloseBraceToken.SpanStart).LineNumber > source.Line(last).LineNumber + 1)
            {
                yield return $"{source.Path}({line}): blank line at block boundary.";
            }

            var baseline = source.Indent(first);
            foreach (var statement in block.Statements.Skip(1))
            {
                var indent = source.Indent(statement.SpanStart);
                if (indent.Length > baseline.Length && indent.StartsWith(baseline))
                {
                    yield return $"{source.Path}({line}): statement indented beyond its siblings.";
                }
            }
        }
    }
}
