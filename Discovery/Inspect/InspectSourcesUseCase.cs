using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Discovery.Inspect;

public class InspectSourcesUseCase
{
    private const int DisplayLimit = 4096;
    private readonly MemberCatalog _catalog = new();
    private readonly SourceOutline _outline = new();
    private readonly SourceExcerpt _excerpt = new();

    public InspectionResult Execute(List<InspectionRequest> requests)
    {
        var lines = new List<string>();
        foreach (var request in requests)
        {
            if (requests.Count > 1)
            {
                lines.Add(request.Path);
            }

            var error = Inspect(request, lines);
            if (error != null)
            {
                return new InspectionResult { Text = string.Join(Environment.NewLine, lines), Error = $"{request.Path}: {error}" };
            }
        }

        return new InspectionResult { Text = string.Join(Environment.NewLine, lines) };
    }

    private string? Inspect(InspectionRequest request, List<string> lines)
    {
        SourceText source;
        try
        {

            var bytes = File.ReadAllBytes(request.Path);
            Encoding encoding = bytes switch
            {
                [0xff, 0xfe, ..] => new UnicodeEncoding(false, true, true),
                [0xfe, 0xff, ..] => new UnicodeEncoding(true, true, true),
                _ => new UTF8Encoding(false, true)
            };
            var content = encoding.GetString(bytes).TrimStart('\uFEFF');
            source = SourceText.From(content);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return error.Message;
        }

        if (request.Around != null && request.Names.Count == 0)
        {
            return _excerpt.Around(source, null, request.Around, lines);
        }

        var basic = request.Path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var root = basic ? VisualBasicSyntaxTree.ParseText(source).GetRoot() : CSharpSyntaxTree.ParseText(source).GetRoot();
        if (root.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return "Invalid source syntax.";
        }

        if (basic && root.DescendantTrivia().Any(t => t.RawKind == (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.ColonTrivia
            && !t.Token.GetNextToken().Text.Equals("Implements", StringComparison.OrdinalIgnoreCase)))
        {
            return "Unsupported VB statement separator.";
        }

        if (request.Outline)
        {
            var outline = _outline.Lines(root);
            lines.AddRange(outline);
        }

        if (request.Comments && request.Names.Count == 0)
        {
            var comments = _excerpt.Comments(root);
            lines.AddRange(comments);
            return null;
        }

        var members = _catalog.Read(root, request);
        foreach (var selector in request.Names)
        {
            var matches = _catalog.Match(members, selector, basic);
            if (request.Overloads)
            {
                return Overloads(matches, lines);
            }

            if (matches.Count != 1)
            {
                var name = selector.Split('(')[0];
                var candidates = matches.Count == 0 ? _catalog.Match(members, name, basic) : matches;
                var options = candidates.Take(2).Select(member => $"'{member.Signature.TrimStart('.')}'");
                var hint = candidates.Count == 0
                    ? "Try inspect with just the file path. Check inactive branches."
                    : $"Try {string.Join(" or ", options)}";
                var reason = matches.Count == 0 ? "not found" : "ambiguous";
                return $"{selector} {reason}. {hint}";
            }

            var error = Show(request, matches[0].Node, lines);
            if (error != null)
            {
                return error;
            }
        }

        return null;
    }

    private string? Show(InspectionRequest request, SyntaxNode node, List<string> lines)
    {
        if (request.Comments)
        {
            var comments = _excerpt.Comments(node);
            lines.AddRange(comments);
            return null;
        }

        if (request.Around != null)
        {
            var source = node.SyntaxTree.GetText();
            return _excerpt.Around(source, node, request.Around, lines);
        }

        if (node.Span.Length > DisplayLimit || node is CS.FieldDeclarationSyntax { Declaration.Variables.Count: > 1 })
        {
            return "Use --around to narrow the selection.";
        }

        var body = node.ToString();
        lines.Add(body);
        return null;
    }

    private string? Overloads(List<InspectionMember> matches, List<string> lines)
    {
        if (matches.Count == 0)
        {
            return "No matching methods for --overloads.";
        }

        var headings = matches.Select(member => $"L{member.Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1} {member.Signature}").ToList();
        var length = headings.Sum(heading => heading.Length + Environment.NewLine.Length);
        if (length > DisplayLimit)
        {
            return "Too many signatures. Narrow --overloads.";
        }

        if (length + matches.Sum(member => member.Node.Span.Length + Environment.NewLine.Length) > DisplayLimit)
        {
            lines.Add("Showing signatures only.");
            lines.AddRange(headings);
            return null;
        }

        for (var index = 0; index < matches.Count; index++)
        {
            lines.Add(headings[index]);
            var body = matches[index].Node.ToString();
            lines.Add(body);
        }

        return null;
    }
}
