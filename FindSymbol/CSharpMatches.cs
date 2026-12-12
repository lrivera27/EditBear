using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.FindSymbol;

internal static class CSharpMatches
{
    internal static IEnumerable<SymbolMatch> Find(string source, string name)
    {
        // Escaped identifiers can spell the name without containing the literal text
        if (!source.Contains(name) && !source.Contains(@"\u") && !source.Contains(@"\U"))
        {
            yield break;
        }

        var tree = CSharpSyntaxTree.ParseText(source);
        var lines = tree.GetText().Lines;
        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || token.ValueText != name || token.Parent is null)
            {
                continue;
            }

            var kind = Classify(token.Parent);
            var member = token.Parent.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            yield return new SymbolMatch
            {
                Kind = kind,
                Line = lines.GetLineFromPosition(token.SpanStart),
                Member = member?.Identifier.ValueText ?? string.Empty,
            };
        }
    }

    private static MatchKind Classify(SyntaxNode node)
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
