using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Discovery.Inspect;

public class InspectSourcesUseCase : IUseCase<List<InspectionRequest>, InspectionResult>
{
    private const int DisplayLimit = 4096;
    private const int SuggestionLimit = 2;
    private readonly MemberCatalog _catalog = new();
    private readonly SourceOutline _outline = new();
    private readonly SourceExcerpt _excerpt = new();

    public Result<InspectionResult> Execute(List<InspectionRequest> requests)
    {
        // Label each file when several requests share the output
        var includePaths = requests.Count > 1;
        var report = new InspectionResult();

        foreach (var request in requests)
        {
            if (includePaths)
            {
                report.Lines.Add(request.Path);
            }

            // Inspect one file at a time and stop at the first failure
            var file = InspectFile(request);

            if (file is Result<InspectionResult>.Failure failure)
            {
                var error = $"{request.Path}: {failure.Error}";

                return IncompleteReport(error, report, failure.PartialResult);
            }

            if (file is Result<InspectionResult>.Success success)
            {
                report.Lines.AddRange(success.Value.Lines);
            }
        }

        return new Result<InspectionResult>.Success(report);
    }

    private Result<InspectionResult> InspectFile(InspectionRequest request)
    {
        SourceText source;

        try
        {
            var bytes = File.ReadAllBytes(request.Path);
            source = DecodeSource(bytes);
        }
        catch (Exception readError) when (readError is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Result<InspectionResult>.Failure(readError.Message);
        }

        // A file-wide excerpt can still be useful when the source has syntax errors
        if (request.Around != null && request.Names.Count == 0)
        {
            return _excerpt.Around(source, null, request.Around);
        }

        var basic = request.Path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var tree = basic ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var error = ValidateSyntax(root, basic);

        if (error != null)
        {
            return new Result<InspectionResult>.Failure(error);
        }

        return InspectSections(request, root, basic);
    }

    private SourceText DecodeSource(byte[] bytes)
    {
        Encoding encoding = bytes switch
        {
            [0xff, 0xfe, ..] => new UnicodeEncoding(false, true, true),
            [0xfe, 0xff, ..] => new UnicodeEncoding(true, true, true),
            _ => new UTF8Encoding(false, true)
        };
        var content = encoding
            .GetString(bytes)
            .TrimStart('\uFEFF');

        return SourceText.From(content);
    }

    private string? ValidateSyntax(SyntaxNode root, bool basic)
    {
        var hasErrors = root
            .GetDiagnostics()
            .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        if (hasErrors)
        {
            return "Invalid source syntax.";
        }

        var hasUnsupportedSeparator = basic && root
            .DescendantTrivia()
            .Any(IsUnsupportedSeparator);

        if (hasUnsupportedSeparator)
        {
            return "Unsupported VB statement separator.";
        }

        return null;
    }

    private bool IsUnsupportedSeparator(SyntaxTrivia trivia)
    {
        if (trivia.RawKind != (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.ColonTrivia)
        {
            return false;
        }

        var nextToken = trivia.Token.GetNextToken();

        return !nextToken.Text.Equals("Implements", StringComparison.OrdinalIgnoreCase);
    }

    private Result<InspectionResult> InspectSections(InspectionRequest request, SyntaxNode root, bool basic)
    {
        var report = new InspectionResult();

        if (request.Outline)
        {
            var outline = _outline.Lines(root);
            report.Lines.AddRange(outline);
        }

        if (request.Comments && request.Names.Count == 0)
        {
            var comments = _excerpt.Comments(root);
            report.Lines.AddRange(comments);

            return new Result<InspectionResult>.Success(report);
        }

        var members = _catalog.Read(root, request);

        foreach (var selector in request.Names)
        {
            var section = InspectSelector(request, selector, members, basic);

            if (section is Result<InspectionResult>.Failure failure)
            {
                return IncompleteReport(failure.Error, report, failure.PartialResult);
            }

            if (section is Result<InspectionResult>.Success success)
            {
                report.Lines.AddRange(success.Value.Lines);
            }

            if (request.Overloads)
            {
                break;
            }
        }

        return new Result<InspectionResult>.Success(report);
    }

    private Result<InspectionResult> InspectSelector(
        InspectionRequest request,
        string selector,
        List<InspectionMember> members,
        bool basic)
    {
        var matches = _catalog.Match(members, selector, basic);

        if (request.Overloads)
        {
            return ReadOverloads(matches);
        }

        if (matches.Count != 1)
        {
            var error = DescribeSelectionError(selector, matches, members, basic);

            return new Result<InspectionResult>.Failure(error);
        }

        return ReadMember(request, matches[0].Node);
    }

    private string DescribeSelectionError(
        string selector,
        List<InspectionMember> matches,
        List<InspectionMember> members,
        bool basic)
    {
        var name = selector.Split('(')[0];
        var candidates = matches.Count == 0 ? _catalog.Match(members, name, basic) : matches;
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
            var comments = _excerpt.Comments(node);
            var result = new InspectionResult { Lines = comments.ToList() };

            return new Result<InspectionResult>.Success(result);
        }

        if (request.Around != null)
        {
            var source = node.SyntaxTree.GetText();

            return _excerpt.Around(source, node, request.Around);
        }

        if (node.Span.Length > DisplayLimit || node is CS.FieldDeclarationSyntax { Declaration.Variables.Count: > 1 })
        {
            return new Result<InspectionResult>.Failure("Use --around to narrow the selection.");
        }

        var body = node.ToString();
        var member = new InspectionResult { Lines = [body] };

        return new Result<InspectionResult>.Success(member);
    }

    private Result<InspectionResult> ReadOverloads(List<InspectionMember> matches)
    {
        if (matches.Count == 0)
        {
            return new Result<InspectionResult>.Failure("No matching methods for --overloads.");
        }

        var headings = matches
            .Select(FormatHeading)
            .ToList();
        var headingLength = headings.Sum(heading => heading.Length + Environment.NewLine.Length);

        if (headingLength > DisplayLimit)
        {
            return new Result<InspectionResult>.Failure("Too many signatures. Narrow --overloads.");
        }

        var bodyLength = matches.Sum(member => member.Node.Span.Length + Environment.NewLine.Length);

        if (headingLength + bodyLength > DisplayLimit)
        {
            var summary = new InspectionResult { Lines = ["Showing signatures only.", .. headings] };

            return new Result<InspectionResult>.Success(summary);
        }

        var bodies = OverloadLines(matches, headings);
        var result = new InspectionResult { Lines = bodies.ToList() };

        return new Result<InspectionResult>.Success(result);
    }

    private IEnumerable<string> OverloadLines(List<InspectionMember> matches, List<string> headings)
    {
        for (var index = 0; index < matches.Count; index++)
        {
            yield return headings[index];

            yield return matches[index].Node.ToString();
        }
    }

    private string FormatHeading(InspectionMember member)
    {
        var span = member.Node
            .GetLocation()
            .GetLineSpan();
        var lineNumber = span.StartLinePosition.Line + 1;

        return $"L{lineNumber} {member.Signature}";
    }

    private Result<InspectionResult> IncompleteReport(
        string error,
        InspectionResult report,
        InspectionResult? partial)
    {
        if (partial == null && report.Lines.Count == 0)
        {
            return new Result<InspectionResult>.Failure(error);
        }

        if (partial == null)
        {
            return new Result<InspectionResult>.Failure(error, report);
        }

        var combined = new InspectionResult { Lines = [.. report.Lines, .. partial.Lines] };

        return new Result<InspectionResult>.Failure(error, combined);
    }
}
