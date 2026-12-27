using EditBear.Writing;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Editing;

public class CheckFormattingUseCase : IUseCase<CheckFormattingRequest, Unit>
{
    public Result<Unit> Execute(CheckFormattingRequest request)
    {
        // Skip the optional spacing checks unless requested
        if (!request.Enabled)
            return new Result<Unit>.Success(Unit.Value);

        // Ignore existing issues and report the first new defect in source order
        foreach (var change in request.Changes)
        {
            // Compare issues by description so line movement is harmless
            var issue = FirstNewIssue(change);

            if (issue != null)
                return new Result<Unit>.Failure(issue);
        }

        return new Result<Unit>.Success(Unit.Value);
    }

    private string? FirstNewIssue(SourceChange change)
    {
        var original = EditSource.Parse(change.Path, change.Original ?? "");
        var current = EditSource.Parse(change.Path, change.Text);
        var issues = Issues(original)
            .Select(Description)
            .ToList();

        foreach (var issue in Issues(current))
        {
            var description = Description(issue);

            if (!issues.Remove(description))
                return issue;
        }

        return null;
    }

    private string Description(string issue)
    {
        return issue
            .Split(": ", 2)
            .Last();
    }

    private IEnumerable<string> Issues(EditSource source)
    {
        var marker = source.DocumentationMarker;
        var docs = source.Comments
            .Where(c => c
                .ToFullString()
                .StartsWith(marker))
            .ToList();

        for (var index = 1; index < docs.Count; index++)
        {
            var last = source.Line(docs[index - 1].FullSpan.End - 1);
            var next = source.Line(docs[index].FullSpan.Start);

            if (next.LineNumber > last.LineNumber + 1 && string.IsNullOrWhiteSpace(source.Text[last.End..next.Start]))
                yield return $"{source.Path}({last.LineNumber + 2}): Keep the {marker} marker.";
        }

        var blockIssues = source.Root
            .DescendantNodes()
            .OfType<BlockSyntax>()
            .Where(block => block.Statements.Count > 0)
            .SelectMany(block => BlockIssues(source, block));

        foreach (var issue in blockIssues)
        {
            yield return issue;
        }
    }

    private IEnumerable<string> BlockIssues(EditSource source, BlockSyntax block)
    {
        var first = block.Statements.First().SpanStart;
        var last = block.Statements.Last().Span.End;
        var line = source.Line(first).LineNumber + 1;
        var leadingGap = source.Line(block.OpenBraceToken.SpanStart).LineNumber + 2 < line;
        var trailingGap = source.Line(block.CloseBraceToken.SpanStart).LineNumber > source.Line(last).LineNumber + 1;

        if (leadingGap || trailingGap)
            yield return $"{source.Path}({line}): blank line at block boundary.";

        var baseline = source.Indent(first);

        foreach (var statement in block.Statements.Skip(1))
        {
            var indent = source.Indent(statement.SpanStart);

            if (indent.Length > baseline.Length && indent.StartsWith(baseline))
                yield return $"{source.Path}({line}): statement indented beyond its siblings.";
        }
    }
}
