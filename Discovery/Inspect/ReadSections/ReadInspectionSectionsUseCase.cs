using Microsoft.CodeAnalysis;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using CSharpKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;
using BasicKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;

namespace EditBear.Discovery.Inspect;

public class ReadInspectionSectionsUseCase(InspectionMemberMatcher matcher)
    : IUseCase<ReadInspectionSectionsRequest, InspectionResult>
{
    private const int DisplayLimit = 4096;

    public Result<InspectionResult> Execute(ReadInspectionSectionsRequest input)
    {
        var request = input.Selection;
        var index = input.Index;
        var root = index.Root;

        // Include the outline before any explicitly requested members
        var report = new InspectionResult { Sections = [.. index.Outline] };

        if (request.Comments && request.Names.Count == 0)
        {
            var comments = Comments(root);
            report.Sections.AddRange(comments);
        }

        // Stop at the first failed selector and preserve earlier sections
        foreach (var selector in request.Names)
        {
            var section = SelectMember(request, selector, index);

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
        IndexInspectionSourceResult index)
    {
        var selected = matcher.Select(index, selector, request.Overloads);

        if (selected is not Result<List<InspectionMember>>.Success { Value: var matches })
            return selected.PropagateFailure<InspectionResult>();

        if (request.Overloads)
            return ReadOverloads(matches);

        return ReadMember(request, matches[0].Node);
    }

    private Result<InspectionResult> ReadMember(InspectionRequest request, SyntaxNode node)
    {
        if (request.Comments)
        {
            var comments = Comments(node);
            var result = new InspectionResult { Sections = comments.ToList() };

            return new Result<InspectionResult>.Success(result);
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

    private Result<InspectionResult> IncompleteReport(string error, InspectionResult report)
    {
        return report.Sections.Count == 0
            ? new Result<InspectionResult>.Failure(error)
            : new Result<InspectionResult>.Failure(error, report);
    }
}
