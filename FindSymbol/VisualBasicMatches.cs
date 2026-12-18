using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.FindSymbol;

internal static class VisualBasicMatches
{
    internal static IEnumerable<SymbolMatch> Find(
        string source,
        ILookup<string, string> spellings,
        bool countOnly)
    {
        if (!spellings.Any(group => source.Contains(group.Key, StringComparison.OrdinalIgnoreCase)))
        {
            yield break;
        }

        var tree = VisualBasicSyntaxTree.ParseText(source);
        var lines = countOnly ? null : tree.GetText().Lines;
        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            if (token.Kind() is not (SyntaxKind.IdentifierToken or SyntaxKind.NewKeyword)
                || token.Parent is not { } node)
            {
                continue;
            }

            foreach (var name in spellings[token.ValueText])
            {
                var match = new SymbolMatch { Name = name, Kind = Classify(node) };
                if (lines == null)
                {
                    yield return match;
                    continue;
                }

                var method = match.Kind == MatchKind.Definition ? null : node.FirstAncestorOrSelf<MethodBlockSyntax>();
                match.Line = lines.GetLineFromPosition(token.SpanStart);
                match.Member = method?.SubOrFunctionStatement.Identifier.ValueText ?? string.Empty;
                yield return match;
            }
        }
    }

    private static MatchKind Classify(SyntaxNode node)
    {
        if (node is TypeStatementSyntax or MethodBaseSyntax or ModifiedIdentifierSyntax
            or EnumStatementSyntax or EnumMemberDeclarationSyntax or TypeParameterSyntax)
        {
            return MatchKind.Definition;
        }

        var target = node.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == node => access,
            QualifiedNameSyntax qualified when qualified.Right == node => qualified,
            _ => node,
        };
        return target.Parent switch
        {
            InvocationExpressionSyntax call when call.Expression == target => MatchKind.Call,
            ObjectCreationExpressionSyntax creation when creation.Type == target => MatchKind.Call,
            RaiseEventStatementSyntax => MatchKind.Call,
            _ => MatchKind.Use,
        };
    }
}
