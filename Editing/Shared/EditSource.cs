using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using V = Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Editing;

public class EditSource
{
    public string Text { get; }
    public string Path { get; }
    public bool Basic { get; }
    public string Newline { get; }
    public SourceText Source { get; }
    public SyntaxNode Root { get; }
    public bool Conditional { get; }
    public List<SyntaxTrivia> Comments
    {
        get => field ??= Root
            .DescendantTrivia()
            .Where(IsComment)
            .ToList();
    }

    public List<string> Directives { get; }
    public List<MethodTarget> Methods { get => field ??= Basic ? BasicMethods() : CSharpMethods(); }
    public string? SyntaxError => Root
        .GetDiagnostics()
        .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error)
        ?.ToString();

    public EditSource(string path, string text)
    {
        Text = text;
        Path = path;
        Basic = path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        Source = SourceText.From(text);
        var first = Source.Lines[0];
        var fullPath = System.IO.Path.GetFullPath(path);
        Newline = first.EndIncludingLineBreak == first.End ? "\n" : text[first.End..first.EndIncludingLineBreak];
        var tree = Basic
            ? V.VisualBasicSyntaxTree.ParseText(Source, new V.VisualBasicParseOptions(documentationMode: DocumentationMode.Diagnose), path)
            : CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose), fullPath);
        Root = tree.GetRoot();
        Conditional = Root.ContainsDirectives && Root
            .DescendantTrivia()
            .Any(t => t.IsKind(SyntaxKind.IfDirectiveTrivia));
        Directives = Root.ContainsDirectives
            ? Root
                .DescendantTrivia()
                .Where(t => t.IsDirective)
                .Select(t => t.ToFullString())
                .ToList()
            : [];
    }

    public EditSource WithChanges(List<TextChange> changes)
    {
        var updated = Source
            .WithChanges(changes)
            .ToString();

        return new EditSource(Path, updated);
    }

    public TextLine Line(int position) => Source.Lines.GetLineFromPosition(position);

    public string Indent(int position)
    {
        var line = Line(position).ToString();

        return line[..(line.Length - line.TrimStart().Length)];
    }

    public string Block(string value, string indent)
    {
        var lines = value
            .ReplaceLineEndings("\n")
            .TrimEnd(' ', '\t')
            .Split('\n')
            .SkipWhile(string.IsNullOrWhiteSpace)
            .ToList();

        if (lines.Count != 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);

        var offset = lines
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Length - l.TrimStart().Length)
            .DefaultIfEmpty()
            .Min();
        var rebased = lines.Select(l => string.IsNullOrWhiteSpace(l) ? "" : indent + l[offset..]);

        return string.Join(Newline, rebased);
    }

    public bool MultilineData(string value)
    {
        if (!value.Contains('\n') && !value.Contains('\r'))
            return false;

        var snippet = new EditSource(Path, value);
        var tokens = snippet.Root.DescendantTokens(descendIntoTrivia: true);

        return tokens.Any(t => t.Text.IndexOfAny(['\r', '\n']) >= 0 && t.Text.Contains('"'))
            || snippet.Root
                .DescendantNodes()
                .Any(n => n is VB.XmlNodeSyntax or VB.InterpolatedStringExpressionSyntax or CS.InterpolatedStringExpressionSyntax
                && n
                    .ToString()
                    .IndexOfAny(['\r', '\n']) >= 0)
            || value.Contains("@\"") && value.Contains("#if");
    }

    public bool IsComment(SyntaxTrivia trivia)
    {
        return Basic
            ? (V.SyntaxKind)trivia.RawKind is V.SyntaxKind.CommentTrivia or V.SyntaxKind.DocumentationCommentTrivia
            : trivia.Kind() is SyntaxKind.MultiLineCommentTrivia or SyntaxKind.SingleLineCommentTrivia
                or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;
    }

    private List<MethodTarget> CSharpMethods()
    {
        var methods = new List<MethodTarget>();

        foreach (var method in Root
            .DescendantNodes()
            .OfType<CS.MethodDeclarationSyntax>())
        {
            var parameters = method.ParameterList.Parameters.Select(p =>
            {
                var modifiers = p.Modifiers.Where(t => t.ValueText is "ref" or "out" or "in");
                var modifier = string.Join(" ", modifiers);

                return p.Type == null ? p.Identifier.Text : $"{modifier} {p.Type}".Trim();
            });
            var body = method.Body;
            methods.Add(new MethodTarget
            {
                Node = method,
                Name = method.Identifier.ValueText,
                Owner = (method.Parent as CS.TypeDeclarationSyntax)?.Identifier.ValueText ?? "",
                Parameters = string.Join(", ", parameters),
                Expression = method.ExpressionBody != null,
                Body = body == null ? method.ExpressionBody?.Expression.Span : TextSpan.FromBounds(body.OpenBraceToken.Span.End, body.CloseBraceToken.SpanStart)
            });
        }

        return methods;
    }

    private List<MethodTarget> BasicMethods()
    {
        var methods = new List<MethodTarget>();

        foreach (var method in Root
            .DescendantNodes()
            .OfType<VB.MethodStatementSyntax>())
        {
            var block = method.Parent as VB.MethodBlockSyntax;
            var owner = method
                .Ancestors()
                .OfType<VB.TypeBlockSyntax>()
                .FirstOrDefault();
            var parameters = method.ParameterList?.Parameters.Select(p =>
            {
                var modifier = p.Modifiers.Any(t => t.RawKind == (int)V.SyntaxKind.ByRefKeyword) ? "ByRef " : "";

                return $"{modifier}{p.AsClause?.Type}{p.Identifier.ArrayRankSpecifiers}";
            });
            methods.Add(new MethodTarget
            {
                Node = block == null ? method : block,
                Name = method.Identifier.ValueText,
                Owner = owner?.BlockStatement.Identifier.ValueText ?? "",
                Parameters = string.Join(", ", parameters ?? []),
                Body = block == null ? null : TextSpan.FromBounds(method.Span.End, block.EndBlockStatement.SpanStart)
            });
        }

        return methods;
    }
}
