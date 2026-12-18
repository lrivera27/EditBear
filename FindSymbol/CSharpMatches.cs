using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.FindSymbol;

internal static class CSharpMatches
{
    internal static IEnumerable<SymbolMatch> Find(string source, HashSet<string> names, bool countOnly)
    {
        // Roslyn decodes escapes and drops formatting characters from identifier values
        if (!names.Any(source.Contains) && !source.Contains(@"\u") && !source.Contains(@"\U")
            && (Ascii.IsValid(source) || !names.Any(name => HasFormattedPrefix(source, name))))
        {
            yield break;
        }

        var tree = CSharpSyntaxTree.ParseText(source);
        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || !names.Contains(token.ValueText) || token.Parent is not { } node)
            {
                continue;
            }

            yield return Describe(token, node, countOnly);
        }
    }

    internal static SymbolMatch Describe(SyntaxToken token, SyntaxNode node, bool countOnly)
    {
        var match = new SymbolMatch { Name = token.ValueText, Kind = Classify(node) };
        if (countOnly)
        {
            return match;
        }

        var member = node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        match.Line = node.SyntaxTree.GetText().Lines.GetLineFromPosition(token.SpanStart);
        match.Member = member?.Identifier.ValueText ?? string.Empty;
        return match;
    }

    private static bool HasFormattedPrefix(ReadOnlySpan<char> source, string name)
    {
        // A hidden formatting character must follow a literal prefix of the requested name
        var searchText = name.AsSpan();
        while (!source.IsEmpty)
        {
            var start = source.IndexOf(name[0]);
            if (start < 0)
            {
                return false;
            }

            var candidate = source[start..];
            var prefix = candidate.CommonPrefixLength(searchText);
            if (prefix < candidate.Length && char.GetUnicodeCategory(candidate[prefix]) == UnicodeCategory.Format)
            {
                return true;
            }

            source = candidate[1..];
        }

        return false;
    }

    internal static MatchKind Classify(SyntaxNode node)
    {
        if (node is BaseTypeDeclarationSyntax or MethodDeclarationSyntax or ConstructorDeclarationSyntax
            or PropertyDeclarationSyntax or EventDeclarationSyntax or EnumMemberDeclarationSyntax
            or VariableDeclaratorSyntax or LocalFunctionStatementSyntax or ParameterSyntax
            or TypeParameterSyntax or DelegateDeclarationSyntax or SingleVariableDesignationSyntax)
        {
            return MatchKind.Definition;
        }

        var target = node.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == node => access,
            MemberBindingExpressionSyntax binding when binding.Name == node => binding,
            _ => node,
        };
        return target.Parent is InvocationExpressionSyntax call && call.Expression == target
            ? MatchKind.Call
            : MatchKind.Use;
    }
}
