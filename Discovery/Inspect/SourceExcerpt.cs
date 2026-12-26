using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using CS = Microsoft.CodeAnalysis.CSharp.SyntaxKind;
using VB = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;

namespace EditBear.Discovery.Inspect;

public class SourceExcerpt
{
    private const int Radius = 4;
    private const int MaxHits = 2;

    public IEnumerable<string> Comments(SyntaxNode scope)
    {
        foreach (var trivia in scope.DescendantTrivia())
        {
            var comment = scope.Language == LanguageNames.CSharp
                ? (CS)trivia.RawKind is CS.SingleLineCommentTrivia or CS.MultiLineCommentTrivia
                    or CS.SingleLineDocumentationCommentTrivia or CS.MultiLineDocumentationCommentTrivia
                : (VB)trivia.RawKind is VB.CommentTrivia or VB.DocumentationCommentTrivia;

            if (!comment)
            {
                continue;
            }

            var span = trivia
                .GetLocation()
                .GetLineSpan();
            var line = span.StartLinePosition.Line + 1;
            var text = trivia
                .ToFullString()
                .Trim();

            yield return $"L{line} {text}";
        }
    }

    public Result<InspectionResult> Around(SourceText source, SyntaxNode? member, string target)
    {
        var scope = member?.Span ?? new TextSpan(0, source.Length);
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

        var lines = MatchingLines(excerpt, first.LineNumber, hits);
        var result = new InspectionResult { Lines = lines.ToList() };

        return new Result<InspectionResult>.Success(result);
    }

    private int MemberStart(SourceText source, int lineStart, int memberStart)
    {
        var prefixSpan = TextSpan.FromBounds(lineStart, memberStart);
        var prefix = source.ToString(prefixSpan);

        return string.IsNullOrWhiteSpace(prefix) ? lineStart : memberStart;
    }

    private IEnumerable<string> MatchingLines(SourceText excerpt, int offset, List<int> hits)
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
                foreach (var line in RangeLines(excerpt, offset, low, high))
                {
                    yield return line;
                }

                low = hit - Radius;
            }

            high = Math.Min(excerpt.Lines.Count - 1, hit + Radius);
        }

        foreach (var line in RangeLines(excerpt, offset, low, high))
        {
            yield return line;
        }

        if (hits.Count > MaxHits)
        {
            yield return "More matches.";
        }
    }

    private IEnumerable<string> RangeLines(SourceText excerpt, int offset, int low, int high)
    {
        yield return $"L{offset + low + 1}-{offset + high + 1}";

        for (var index = low; index <= high; index++)
        {
            yield return excerpt.Lines[index].ToString();
        }
    }
}
