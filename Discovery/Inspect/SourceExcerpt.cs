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

            var line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            yield return $"L{line} {trivia.ToFullString().Trim()}";
        }
    }

    public string? Around(SourceText source, SyntaxNode? member, string target, List<string> lines)
    {
        var scope = member?.Span ?? new TextSpan(0, source.Length);
        var first = source.Lines.GetLineFromPosition(scope.Start);
        var last = source.Lines.GetLineFromPosition(scope.End);
        var start = member != null && !string.IsNullOrWhiteSpace(source.ToString(TextSpan.FromBounds(first.Start, scope.Start)))
            ? scope.Start : first.Start;
        var span = TextSpan.FromBounds(start, scope.End);
        var excerpt = source.GetSubText(span);
        var hits = excerpt.Lines.Where(line => line.ToString().Contains(target, StringComparison.Ordinal))
            .Take(MaxHits + 1).Select(line => line.LineNumber).ToList();
        if (hits.Count == 0)
        {
            var hint = member == null ? "" : $" Method found L{first.LineNumber + 1}-{last.LineNumber + 1}, omit --around.";
            return "No exact match for --around." + hint;
        }

        var low = Math.Max(0, hits[0] - Radius);
        var high = Math.Min(excerpt.Lines.Count - 1, hits[0] + Radius);
        foreach (var hit in hits.Skip(1).Take(MaxHits - 1))
        {
            if (hit - Radius > high + 1)
            {
                Append(excerpt, lines, first.LineNumber, low, high);
                low = hit - Radius;
            }

            high = Math.Min(excerpt.Lines.Count - 1, hit + Radius);
        }

        Append(excerpt, lines, first.LineNumber, low, high);
        if (hits.Count > MaxHits)
        {
            lines.Add("More matches.");
        }

        return null;
    }

    private void Append(SourceText excerpt, List<string> lines, int offset, int low, int high)
    {
        lines.Add($"L{offset + low + 1}-{offset + high + 1}");
        for (var i = low; i <= high; i++)
        {
            var line = excerpt.Lines[i].ToString();
            lines.Add(line);
        }
    }
}
