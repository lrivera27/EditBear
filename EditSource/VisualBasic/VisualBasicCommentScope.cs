using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.EditSource;

internal static class VisualBasicCommentScope
{
    internal static SyntaxSelection<SyntaxNode> Find(SyntaxNode root, string name)
    {
        var normalized = name.ToUpperInvariant();
        var selector = new MethodSelector(normalized);
        var candidates = root.DescendantNodes().OfType<MethodStatementSyntax>().Where(method =>
        {
            var owner = method.FirstAncestorOrSelf<TypeBlockSyntax>();
            if (owner == null)
            {
                return false;
            }

            var type = owner.BlockStatement.Identifier.ValueText.ToUpperInvariant();
            var member = method.Identifier.ValueText.ToUpperInvariant();
            return selector.MatchesName(type, member);
        }).ToList();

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
            var signatures = candidates.Select(method => selector.Method + Signature(method));
            var hint = MethodSelector.Suggestions(signatures, MethodSelector.OutlineHint);
            return new SyntaxSelection<SyntaxNode> { Error = $"Choose one unique VB method for '{name}'." + hint };
        }

        var declaration = matches[0];
        return new SyntaxSelection<SyntaxNode>
        {
            Node = declaration.Parent is MethodBlockSyntax block ? block : declaration,
        };
    }

    private static string Signature(MethodStatementSyntax method)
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
