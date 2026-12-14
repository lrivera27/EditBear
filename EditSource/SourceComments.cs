using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.EditSource;

internal static class SourceComments
{
    internal static SyntaxSelection<SyntaxNode> Select(string source, string? name, bool isVisualBasic)
    {
        var tree = Parse(source, isVisualBasic);
        var root = tree.GetRoot();
        var error = SyntaxError(root);
        if (error != null)
        {
            return new SyntaxSelection<SyntaxNode> { Error = $"Fix the syntax error first. {error}" };
        }

        if (string.IsNullOrEmpty(name))
        {
            return new SyntaxSelection<SyntaxNode> { Node = root };
        }

        if (root is CompilationUnitSyntax csharp)
        {
            var method = CSharpMethod.Find(csharp, name, requireBody: false);
            return new SyntaxSelection<SyntaxNode> { Node = method.Node, Error = method.Error };
        }

        return VisualBasicMethod.Find(root, name, requireBody: false);
    }

    internal static IEnumerable<SyntaxTrivia> Enumerate(SyntaxNode scope)
    {
        return scope.DescendantTrivia().Where(IsComment);
    }

    internal static bool Contains(SyntaxNode scope, TextSpan match)
    {
        if (!scope.FullSpan.Contains(match))
        {
            return false;
        }

        var trivia = scope.FindTrivia(match.Start);
        return IsComment(trivia) && trivia.FullSpan.Contains(match);
    }

    internal static string ValidateUpdate(SyntaxNode scope, string updated)
    {
        // An inserted newline or block terminator could expose text as executable code
        var original = scope.SyntaxTree.GetRoot();
        var source = SourceText.From(updated);
        var revised = scope.SyntaxTree.WithChangedText(source).GetRoot();
        var before = OutsideComments(original);
        var after = OutsideComments(revised);
        if (!before.SequenceEqual(after))
        {
            return "would change comment boundaries or text outside comments.";
        }

        if (!revised.ContainsDiagnostics)
        {
            return string.Empty;
        }

        var error = SyntaxError(revised);
        if (error != null)
        {
            return $"would invalidate the comment. {error}";
        }

        // The matching code segments establish a one-to-one correspondence between comments
        var prior = Enumerate(original).ToList();
        var index = 0;
        foreach (var comment in Enumerate(revised))
        {
            var previous = prior[index++];
            if (comment.HasStructure && comment.ContainsDiagnostics && !previous.ContainsDiagnostics)
            {
                return "would break XML documentation. Check tags and write &amp; for a literal ampersand.";
            }
        }

        return string.Empty;
    }

    private static IEnumerable<string> OutsideComments(SyntaxNode root)
    {
        var source = root.SyntaxTree.GetText();
        var start = 0;
        foreach (var comment in Enumerate(root))
        {
            var preceding = TextSpan.FromBounds(start, comment.FullSpan.Start);
            yield return source.ToString(preceding);
            start = comment.FullSpan.End;
        }

        var tail = TextSpan.FromBounds(start, source.Length);
        yield return source.ToString(tail);
    }

    internal static bool IsComment(SyntaxTrivia trivia)
    {
        if (trivia.Language == LanguageNames.VisualBasic)
        {
            return (VB.SyntaxKind)trivia.RawKind is VB.SyntaxKind.CommentTrivia or VB.SyntaxKind.DocumentationCommentTrivia;
        }

        return trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
            or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;
    }

    internal static SyntaxTree Parse(string source, bool isVisualBasic)
    {
        const DocumentationMode mode = DocumentationMode.Diagnose;
        if (isVisualBasic)
        {
            var options = VB.VisualBasicParseOptions.Default.WithDocumentationMode(mode);
            return VB.VisualBasicSyntaxTree.ParseText(source, options);
        }

        var csharp = CSharpParseOptions.Default.WithDocumentationMode(mode);
        return CSharpSyntaxTree.ParseText(source, csharp);
    }

    private static Diagnostic? SyntaxError(SyntaxNode root)
    {
        return root.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
    }
}
