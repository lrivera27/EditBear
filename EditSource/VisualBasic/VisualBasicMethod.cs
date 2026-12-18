using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.EditSource;

internal static class VisualBasicMethod
{
    internal static SyntaxSelection<SyntaxNode> Parse(string source)
    {
        var root = VisualBasicSyntaxTree.ParseText(source).GetRoot();
        var error = root.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
        if (error != null)
        {
            return new SyntaxSelection<SyntaxNode> { Error = $"Fix the VB syntax error first. {error}" };
        }

        // Body edits replace whole lines. Only the class header can share a line with Implements
        if (root.ContainsDirectives || source.Contains(':') && root.DescendantTrivia().Any(UnsupportedSeparator))
        {
            return new SyntaxSelection<SyntaxNode> { Error = "Choose VB declarations on separate lines without directives." };
        }

        return new SyntaxSelection<SyntaxNode> { Node = root };
    }

    internal static bool ContainsMultilineLiteral(string text)
    {
        if (text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) < 0)
        {
            return false;
        }

        // Only the VB parser recognizes interpolated text and XML in context
        var root = VisualBasicSyntaxTree.ParseText(text).GetRoot();
        // Whitespace between XML elements can span lines without a multiline token
        return root.DescendantTokens().Any(token => token.Text.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0
                || token.LeadingTrivia.Any(SyntaxKind.DisabledTextTrivia))
            || root.DescendantNodes().OfType<XmlNodeSyntax>().Any(node =>
                text.AsSpan(node.SpanStart, node.Span.Length).IndexOfAny(FileContent.LineBreakCharacters) >= 0);
    }

    private static bool UnsupportedSeparator(SyntaxTrivia trivia)
    {
        return trivia.IsKind(SyntaxKind.ColonTrivia)
            && !(trivia.Token.Parent is ClassStatementSyntax && trivia.Token.GetNextToken().IsKind(SyntaxKind.ImplementsKeyword));
    }

    internal static SyntaxSelection<SyntaxNode> Find(string source, string name)
    {
        var parsed = Parse(source);
        return parsed.Node is { } root ? Find(root, name) : parsed;
    }

    internal static SyntaxSelection<SyntaxNode> Find(SyntaxNode root, string name, bool requireBody = true)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new SyntaxSelection<SyntaxNode> { Error = MethodSelector.MissingName };
        }

        var normalized = name.ToUpperInvariant();
        var selector = new MethodSelector(normalized);
        var candidates = Candidates(root, selector, requireBody).ToList();

        var matches = candidates.Where(method =>
        {
            if (!selector.HasSignature)
            {
                return true;
            }

            var signature = Signature(method);
            return selector.MatchesSignature(signature);
        }).Take(2).ToList();
        if (matches.Count != 1)
        {
            var choices = matches.Count == 0 ? candidates : matches;
            var signatures = choices.Select(QualifiedName);
            var hint = MethodSelector.Suggestions(signatures, MethodSelector.OutlineHint);
            return new SyntaxSelection<SyntaxNode> { Error = $"Choose one unique VB method for '{name}'." + hint };
        }

        var declaration = matches[0];
        return new SyntaxSelection<SyntaxNode>
        {
            Node = declaration.Parent is MethodBlockBaseSyntax block ? block : declaration,
        };
    }

    internal static IEnumerable<MethodBaseSyntax> Candidates(
        SyntaxNode root,
        MethodSelector selector,
        bool requireBody)
    {
        return root.DescendantNodes(node => node is CompilationUnitSyntax or NamespaceBlockSyntax
                or TypeBlockSyntax or MethodBlockBaseSyntax)
            .OfType<MethodBaseSyntax>()
            .Where(method =>
            {
                if (method is not (MethodStatementSyntax or SubNewStatementSyntax)
                    || requireBody && method.Parent is not MethodBlockBaseSyntax)
                {
                    return false;
                }

                var owner = method.FirstAncestorOrSelf<TypeBlockSyntax>();
                if (owner == null)
                {
                    return false;
                }

                var type = owner.BlockStatement.Identifier.ValueText.ToUpperInvariant();
                var member = method is MethodStatementSyntax named ? named.Identifier.ValueText.ToUpperInvariant() : "NEW";
                return selector.MatchesName(type, member);
            });
    }

    internal static string QualifiedName(MethodBaseSyntax method)
    {
        var owner = method.Ancestors().OfType<TypeBlockSyntax>().First();
        var member = method is MethodStatementSyntax named ? named.Identifier.ValueText : "New";
        var signature = Signature(method);
        return $"{owner.BlockStatement.Identifier.ValueText}.{member}{signature}";
    }

    internal static string Signature(MethodBaseSyntax method)
    {
        if (method.ParameterList == null)
        {
            return "()";
        }

        var types = new List<string>();
        foreach (var parameter in method.ParameterList.Parameters)
        {
            if (parameter.AsClause == null)
            {
                return string.Empty;
            }

            var byRef = parameter.Modifiers.Any(token => token.IsKind(SyntaxKind.ByRefKeyword));
            var prefix = byRef ? "BYREF " : string.Empty;
            var type = parameter.AsClause.Type.ToString().ToUpperInvariant();
            types.Add(prefix + type + parameter.Identifier.ArrayRankSpecifiers);
        }

        return $"({string.Join(", ", types)})";
    }
}
