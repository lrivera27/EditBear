using System.IO.Enumeration;
using Microsoft.CodeAnalysis;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery.Inspect;

public class MemberCatalog
{
    public List<InspectionMember> Read(SyntaxNode root, InspectionRequest request)
    {
        var members = new List<InspectionMember>();
        foreach (var node in root.DescendantNodes())
        {
            if (request.Field && node is CS.FieldDeclarationSyntax field)
            {
                var owner = (field.Parent as CS.TypeDeclarationSyntax)?.Identifier.ValueText ?? "";
                foreach (var variable in field.Declaration.Variables)
                {
                    members.Add(new InspectionMember { Node = field, Name = variable.Identifier.ValueText, Owner = owner });
                }

                continue;
            }

            if (request.Constructor && node is CS.ConstructorDeclarationSyntax constructor
                && !constructor.Modifiers.Any(token => token.Text == "static"))
            {
                var parameters = constructor.ParameterList.Parameters.Select(CSharpType);
                members.Add(new InspectionMember
                {
                    Node = node,
                    Name = constructor.Identifier.ValueText,
                    Parameters = $"({string.Join(", ", parameters)})"
                });
                continue;
            }

            if (request.Constructor || request.Field)
            {
                continue;
            }

            if (node is CS.MethodDeclarationSyntax method)
            {
                var parameters = method.ParameterList.Parameters.Select(CSharpType);
                members.Add(new InspectionMember
                {
                    Node = node,
                    Owner = (method.Parent as CS.TypeDeclarationSyntax)?.Identifier.ValueText ?? "",
                    Name = method.Identifier.ValueText,
                    Parameters = $"({string.Join(", ", parameters)})"
                });
            }

            if (node is VB.MethodBlockSyntax block && block.Parent is VB.TypeBlockSyntax type)
            {
                var header = block.SubOrFunctionStatement;
                var parameters = header.ParameterList?.Parameters.Select(BasicType) ?? [];
                members.Add(new InspectionMember
                {
                    Node = node,
                    Owner = type.BlockStatement.Identifier.ValueText,
                    Name = header.Identifier.ValueText,
                    Parameters = $"({string.Join(", ", parameters)})"
                });
            }
        }

        return members;
    }

    private string CSharpType(CS.ParameterSyntax parameter)
    {
        var modifiers = parameter.Modifiers.Select(token => token.Text).Where(text => text is "in" or "ref" or "out");
        return $"{string.Join(" ", modifiers)} {parameter.Type}".Trim();
    }

    private string BasicType(VB.ParameterSyntax parameter)
    {
        var byRef = parameter.Modifiers.Any(token => token.Text.Equals("ByRef", StringComparison.OrdinalIgnoreCase));
        var type = parameter.AsClause?.Type.ToString().ToUpperInvariant() ?? "OBJECT";
        return (byRef ? "ByRef " : "") + type + parameter.Identifier.ArrayBounds + parameter.Identifier.ArrayRankSpecifiers;
    }

    public List<InspectionMember> Match(List<InspectionMember> members, string selector, bool basic)
    {
        var comparison = basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var open = selector.IndexOf('(');
        var target = open < 0 ? selector : selector[..open];
        var dot = target.LastIndexOf('.');
        var name = target[(dot + 1)..];
        var types = open < 0 ? null : Compact(selector[open..]);
        return members.Where(member => dot < 0 || member.Owner.Equals(target[..dot], comparison))
            .Where(member => FileSystemName.MatchesSimpleExpression(name, member.Name, basic))
            .Where(member => types == null || Compact(member.Parameters).Equals(types, comparison))
            .ToList();
    }

    private string Compact(string text)
    {
        var characters = text.Where(c => !char.IsWhiteSpace(c));
        return string.Concat(characters);
    }
}
