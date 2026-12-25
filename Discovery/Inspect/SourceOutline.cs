using Microsoft.CodeAnalysis;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery.Inspect;

public class SourceOutline
{
    public IEnumerable<string> Lines(SyntaxNode root)
    {
        var statements = root.ChildNodes().OfType<CS.GlobalStatementSyntax>().ToList();
        if (statements.Count > 0)
        {
            var first = statements[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var last = statements[^1].GetLocation().GetLineSpan().EndLinePosition.Line + 1;
            yield return $"{Range(first, last)} top-level statements";
        }

        foreach (var node in root.DescendantNodes())
        {
            var header = Header(node);
            if (header == null)
            {
                continue;
            }

            var span = node.GetLocation().GetLineSpan();
            var range = Range(span.StartLinePosition.Line + 1, span.EndLinePosition.Line + 1);
            var depth = node.Ancestors().Count(parent => parent is CS.BaseTypeDeclarationSyntax);
            var indentation = new string(' ', depth * 2);
            yield return $"{indentation}{range} {header.ReplaceLineEndings(" ").Trim()}";
        }
    }

    private string Range(int first, int last)
    {
        return first == last ? $"{first}" : $"{first}-{last}";
    }

    private string? Header(SyntaxNode node)
    {
        return node switch
        {
            CS.BaseTypeDeclarationSyntax type => Before(node, type.OpenBraceToken.SpanStart),
            CS.BaseMethodDeclarationSyntax method => Before(node, method.ParameterList.Span.End),
            CS.BasePropertyDeclarationSyntax property => Before(node, property.AccessorList?.SpanStart
                ?? property.ChildNodes().OfType<CS.ArrowExpressionClauseSyntax>().FirstOrDefault()?.SpanStart ?? node.Span.End),
            CS.BaseFieldDeclarationSyntax field => Before(node, field.Declaration.Type.Span.End)
                + " " + string.Join(", ", field.Declaration.Variables.Select(variable => variable.Identifier.Text)),
            CS.DelegateDeclarationSyntax declaration => Before(node, declaration.ParameterList.Span.End),
            VB.TypeBlockSyntax basic when basic is not VB.InterfaceBlockSyntax => basic.BlockStatement.ToString(),
            VB.MethodBlockBaseSyntax block => block.BlockStatement.ToString(),
            VB.PropertyBlockSyntax property => property.PropertyStatement.ToString(),
            VB.PropertyStatementSyntax property when property.Parent is VB.TypeBlockSyntax and not VB.InterfaceBlockSyntax
                => Before(node, property.Initializer?.SpanStart ?? node.Span.End),
            VB.FieldDeclarationSyntax field => Before(node, field.Declarators.FirstOrDefault()?.Initializer?.SpanStart ?? node.Span.End),
            _ => null
        };
    }

    private string Before(SyntaxNode node, int position)
    {
        var length = Math.Clamp(position - node.SpanStart, 0, node.Span.Length);
        return node.ToString()[..length];
    }
}
