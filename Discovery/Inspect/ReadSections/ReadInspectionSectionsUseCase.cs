using System.IO.Enumeration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using CSharpKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;
using BasicKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;

namespace EditBear.Discovery.Inspect;

public class ReadInspectionSectionsUseCase : IUseCase<ReadInspectionSectionsRequest, InspectionResult>
{
    private const int DisplayLimit = 4096;
    private const int SuggestionLimit = 2;
    private const int Radius = 4;
    private const int MaxHits = 2;

    public Result<InspectionResult> Execute(ReadInspectionSectionsRequest input)
    {
        var request = input.Selection;
        var source = input.Source;

        // Match literal text without requiring a valid syntax tree
        if (request.Around != null && request.Names.Count == 0)
            return Around(source.Text, null, request.Around);

        if (source.Root == null)
            return new Result<InspectionResult>.Failure("Expected a parsed source file.");

        // Include the outline before any explicitly requested members
        var report = new InspectionResult { Sections = [.. source.Outline] };

        if (request.Comments && request.Names.Count == 0)
        {
            var comments = Comments(source.Root);
            report.Sections.AddRange(comments);
        }

        // Stop at the first failed selector and preserve earlier sections
        foreach (var selector in request.Names)
        {
            var section = SelectMember(request, selector, source.Members, source.Root.Language);

            if (section is Result<InspectionResult>.Failure failure)
                return IncompleteReport(failure.Error, report);

            if (section is Result<InspectionResult>.Success success)
                report.Sections.AddRange(success.Value.Sections);

            if (request.Overloads)
                break;
        }

        return new Result<InspectionResult>.Success(report);
    }

    private Result<InspectionResult> SelectMember(
        InspectionRequest request,
        string selector,
        List<InspectionMember> members,
        string language)
    {
        var basic = language == LanguageNames.VisualBasic;
        var matches = Match(members, selector, basic);

        if (request.Overloads)
            return ReadOverloads(matches);

        if (matches.Count != 1)
        {
            var error = DescribeSelectionError(selector, matches, members, basic);

            return new Result<InspectionResult>.Failure(error);
        }

        return ReadMember(request, matches[0].Node);
    }

    private List<InspectionMember> Match(List<InspectionMember> members, string selector, bool basic)
    {
        var comparison = basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var open = selector.IndexOf('(');
        var target = open < 0 ? selector : selector[..open];
        var dot = target.LastIndexOf('.');
        var name = target[(dot + 1)..];
        var types = open < 0 ? null : Compact(selector[open..]);

        return members
            .Where(member => dot < 0 || member.Owner.Equals(target[..dot], comparison))
            .Where(member => FileSystemName.MatchesSimpleExpression(name, member.Name, basic))
            .Where(member => types == null || Compact(member.Parameters).Equals(types, comparison))
            .ToList();
    }

    private string Compact(string text)
    {
        var characters = text.Where(c => !char.IsWhiteSpace(c));

        return string.Concat(characters);
    }

    private string DescribeSelectionError(
        string selector,
        List<InspectionMember> matches,
        List<InspectionMember> members,
        bool basic)
    {
        var name = selector.Split('(')[0];
        var candidates = matches.Count == 0 ? Match(members, name, basic) : matches;
        var options = candidates
            .Take(SuggestionLimit)
            .Select(member => $"'{member.Signature.TrimStart('.')}'");
        var hint = candidates.Count == 0
            ? "Try inspect with just the file path. Check inactive branches."
            : $"Try {string.Join(" or ", options)}";
        var reason = matches.Count == 0 ? "not found" : "ambiguous";

        return $"{selector} {reason}. {hint}";
    }

    private Result<InspectionResult> ReadMember(InspectionRequest request, SyntaxNode node)
    {
        if (request.Comments)
        {
            var comments = Comments(node);
            var result = new InspectionResult { Sections = comments.ToList() };

            return new Result<InspectionResult>.Success(result);
        }

        if (request.Around != null)
        {
            var source = node.SyntaxTree.GetText();

            return Around(source, node, request.Around);
        }

        var exceedsLimit = node.Span.Length > DisplayLimit;
        var multipleFields = node is CS.FieldDeclarationSyntax { Declaration.Variables.Count: > 1 };

        if (exceedsLimit || multipleFields)
            return new Result<InspectionResult>.Failure("Use --around to narrow the selection.");

        var body = new InspectionSection { Kind = InspectionKind.Source, Text = node.ToString() };
        var member = new InspectionResult { Sections = [body] };

        return new Result<InspectionResult>.Success(member);
    }

    private Result<InspectionResult> ReadOverloads(List<InspectionMember> matches)
    {
        if (matches.Count == 0)
            return new Result<InspectionResult>.Failure("No matching methods for --overloads.");

        var headings = matches
            .Select(Signature)
            .ToList();
        var headingLength = headings.Sum(heading => $"L{heading.FirstLine} {heading.Text}".Length + Environment.NewLine.Length);

        if (headingLength > DisplayLimit)
            return new Result<InspectionResult>.Failure("Too many signatures. Narrow --overloads.");

        var bodyLength = matches.Sum(member => member.Node.Span.Length + Environment.NewLine.Length);
        var result = new InspectionResult();

        if (headingLength + bodyLength > DisplayLimit)
        {
            result.Sections.Add(new InspectionSection { Kind = InspectionKind.SignaturesOnly });
            result.Sections.AddRange(headings);

            return new Result<InspectionResult>.Success(result);
        }

        for (var index = 0; index < matches.Count; index++)
        {
            result.Sections.Add(headings[index]);
            var body = matches[index].Node.ToString();
            result.Sections.Add(new InspectionSection { Kind = InspectionKind.Source, Text = body });
        }

        return new Result<InspectionResult>.Success(result);
    }

    private InspectionSection Signature(InspectionMember member)
    {
        var span = member.Node
            .GetLocation()
            .GetLineSpan();

        return new InspectionSection
        {
            Kind = InspectionKind.Signature,
            FirstLine = span.StartLinePosition.Line + 1,
            Text = member.Signature
        };
    }

    private IEnumerable<InspectionSection> Comments(SyntaxNode scope)
    {
        foreach (var trivia in scope.DescendantTrivia())
        {
            var comment = scope.Language == LanguageNames.CSharp
                ? (CSharpKind)trivia.RawKind is CSharpKind.SingleLineCommentTrivia or CSharpKind.MultiLineCommentTrivia
                    or CSharpKind.SingleLineDocumentationCommentTrivia or CSharpKind.MultiLineDocumentationCommentTrivia
                : (BasicKind)trivia.RawKind is BasicKind.CommentTrivia or BasicKind.DocumentationCommentTrivia;

            if (!comment)
                continue;

            var span = trivia
                .GetLocation()
                .GetLineSpan();
            var line = span.StartLinePosition.Line + 1;
            var text = trivia
                .ToFullString()
                .Trim();

            yield return new InspectionSection { Kind = InspectionKind.Comment, FirstLine = line, Text = text };
        }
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

    private Result<InspectionResult> IncompleteReport(string error, InspectionResult report)
    {
        return report.Sections.Count == 0
            ? new Result<InspectionResult>.Failure(error)
            : new Result<InspectionResult>.Failure(error, report);
    }
}
