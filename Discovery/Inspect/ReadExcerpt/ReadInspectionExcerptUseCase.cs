using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Discovery.Inspect;

public class ReadInspectionExcerptUseCase(InspectionMemberMatcher matcher)
    : IUseCase<ReadInspectionExcerptRequest, InspectionResult>
{
    private const int Radius = 4;
    private const int MaxHits = 2;

    public Result<InspectionResult> Execute(ReadInspectionExcerptRequest input)
    {
        var target = input.Selection.Around;

        if (string.IsNullOrWhiteSpace(target))
            return new Result<InspectionResult>.Failure("Expected text for --around.");

        // A file-wide excerpt needs only the decoded text
        if (input.Selection.Names.Count == 0)
            return Around(input.Text, null, target);

        if (input.Index == null)
            return new Result<InspectionResult>.Failure("Expected a member index.");

        // Resolve the named member before searching inside its bounds
        var selected = matcher.Select(input.Index, input.Selection.Names[0], overloads: false);

        if (selected is not Result<List<InspectionMember>>.Success { Value: var members })
            return selected.PropagateFailure<InspectionResult>();

        // Clip the excerpt to the matching declaration
        return Around(input.Text, members[0].Node, target);
    }

    private Result<InspectionResult> Around(SourceText source, SyntaxNode? member, string target)
    {
        var scope = member == null ? new TextSpan(0, source.Length) : member.Span;
        var first = source.Lines.GetLineFromPosition(scope.Start);
        var start = member == null ? first.Start : MemberStart(source, first.Start, scope.Start);
        var span = TextSpan.FromBounds(start, scope.End);
        var excerpt = source.GetSubText(span);
        var hits = excerpt.Lines
            .Where(line => line
                .ToString()
                .Contains(target, StringComparison.Ordinal))
            .Take(MaxHits + 1)
            .Select(line => line.LineNumber)
            .ToList();

        if (hits.Count == 0)
        {
            var last = source.Lines.GetLineFromPosition(scope.End);
            var hint = member == null ? "" : $" Method found L{first.LineNumber + 1}-{last.LineNumber + 1}, omit --around.";

            return new Result<InspectionResult>.Failure("No exact match for --around." + hint);
        }

        var sections = MatchingSections(excerpt, first.LineNumber, hits);
        var result = new InspectionResult { Sections = sections.ToList() };

        return new Result<InspectionResult>.Success(result);
    }

    private int MemberStart(SourceText source, int lineStart, int memberStart)
    {
        var prefixSpan = TextSpan.FromBounds(lineStart, memberStart);
        var prefix = source.ToString(prefixSpan);

        return string.IsNullOrWhiteSpace(prefix) ? lineStart : memberStart;
    }

    private IEnumerable<InspectionSection> MatchingSections(SourceText excerpt, int offset, List<int> hits)
    {
        var low = Math.Max(0, hits[0] - Radius);
        var high = Math.Min(excerpt.Lines.Count - 1, hits[0] + Radius);
        var remaining = hits
            .Skip(1)
            .Take(MaxHits - 1);

        foreach (var hit in remaining)
        {
            if (hit - Radius > high + 1)
            {
                yield return Excerpt(excerpt, offset, low, high);

                low = hit - Radius;
            }

            high = Math.Min(excerpt.Lines.Count - 1, hit + Radius);
        }

        yield return Excerpt(excerpt, offset, low, high);

        if (hits.Count > MaxHits)
            yield return new InspectionSection { Kind = InspectionKind.MoreMatches };
    }

    private InspectionSection Excerpt(SourceText excerpt, int offset, int low, int high)
    {
        var lines = new List<string>();

        for (var index = low; index <= high; index++)
        {
            var line = excerpt.Lines[index].ToString();
            lines.Add(line);
        }

        return new InspectionSection
        {
            Kind = InspectionKind.Excerpt,
            FirstLine = offset + low + 1,
            LastLine = offset + high + 1,
            Text = string.Join(Environment.NewLine, lines)
        };
    }
}
