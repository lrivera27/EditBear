using Microsoft.CodeAnalysis;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery.Inspect;

public class IndexInspectionSourceUseCase : IUseCase<IndexInspectionSourceRequest, IndexInspectionSourceResult>
{
    public Result<IndexInspectionSourceResult> Execute(IndexInspectionSourceRequest input)
    {
        var source = input.Source;
        var request = input.Selection;

        if (source.Root == null)
            return new Result<IndexInspectionSourceResult>.Failure("Expected a parsed source file.");

        // Collect declaration ranges only when the outline was requested
        var outline = request.Outline
            ? Outline(source.Root).ToArray()
            : Array.Empty<InspectionSection>();

        // Limit the index to the requested kind of member
        var members = request.Names.Count > 0
            ? ReadMembers(source.Root, request).ToArray()
            : Array.Empty<InspectionMember>();
        var index = new IndexInspectionSourceResult
        {
            Text = source.Text,
            Root = source.Root,
            Outline = outline,
            Members = members
        };

        return new Result<IndexInspectionSourceResult>.Success(index);
    }

    private IEnumerable<InspectionSection> Outline(SyntaxNode root)
    {
        var statements = root
            .ChildNodes()
            .OfType<CS.GlobalStatementSyntax>()
            .ToArray();

        if (statements.Length > 0)
        {
            yield return new InspectionSection
            {
                Kind = InspectionKind.TopLevelStatements,
                FirstLine = StartLine(statements[0]),
                LastLine = EndLine(statements[^1])
            };
        }

        foreach (var node in root.DescendantNodes())
        {
            var header = Header(node);

            if (header == null)
                continue;

            var depth = node
                .Ancestors()
                .Count(parent => parent is CS.BaseTypeDeclarationSyntax);

            yield return new InspectionSection
            {
                Kind = InspectionKind.Declaration,
                Text = header,
                FirstLine = StartLine(node),
                LastLine = EndLine(node),
                Depth = depth
            };
        }
    }

    private int StartLine(SyntaxNode node)
    {
        return node
            .GetLocation()
            .GetLineSpan().StartLinePosition.Line + 1;
    }

    private int EndLine(SyntaxNode node)
    {
        return node
            .GetLocation()
            .GetLineSpan().EndLinePosition.Line + 1;
    }

    private string? Header(SyntaxNode node)
    {
        return node switch
        {
            CS.BaseTypeDeclarationSyntax type => Before(node, type.OpenBraceToken.SpanStart),
            CS.BaseMethodDeclarationSyntax method => Before(node, method.ParameterList.Span.End),
            CS.BasePropertyDeclarationSyntax property => PropertyHeader(property),
            CS.BaseFieldDeclarationSyntax field => FieldHeader(field),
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

    private string PropertyHeader(CS.BasePropertyDeclarationSyntax property)
    {
        var arrow = property
            .ChildNodes()
            .OfType<CS.ArrowExpressionClauseSyntax>()
            .FirstOrDefault();

        return Before(property, property.AccessorList?.SpanStart ?? arrow?.SpanStart ?? property.Span.End);
    }

    private string FieldHeader(CS.BaseFieldDeclarationSyntax field)
    {
        var type = Before(field, field.Declaration.Type.Span.End);
        var names = field.Declaration.Variables.Select(variable => variable.Identifier.Text);

        return $"{type} {string.Join(", ", names)}";
    }

    private string Before(SyntaxNode node, int position)
    {
        var length = Math.Clamp(position - node.SpanStart, 0, node.Span.Length);

        return node.ToString()[..length];
    }

    private IEnumerable<InspectionMember> ReadMembers(SyntaxNode root, InspectionRequest request)
    {
        var nodes = root.DescendantNodes();

        if (request.Field)
        {
            return nodes
                .OfType<CS.FieldDeclarationSyntax>()
                .SelectMany(Fields);
        }

        if (request.Constructor)
        {
            return nodes
                .OfType<CS.ConstructorDeclarationSyntax>()
                .Where(constructor => !constructor.Modifiers.Any(token => token.Text == "static"))
                .Select(Constructor);
        }

        if (root.Language == LanguageNames.VisualBasic)
        {
            return nodes
                .OfType<VB.MethodBlockSyntax>()
                .Where(block => block.Parent is VB.TypeBlockSyntax)
                .Select(BasicMethod);
        }

        return nodes
            .OfType<CS.MethodDeclarationSyntax>()
            .Select(CSharpMethod);
    }

    private IEnumerable<InspectionMember> Fields(CS.FieldDeclarationSyntax field)
    {
        var owner = (field.Parent as CS.TypeDeclarationSyntax)?.Identifier.ValueText ?? string.Empty;

        return field.Declaration.Variables.Select(variable => new InspectionMember
        {
            Node = field,
            Name = variable.Identifier.ValueText,
            Owner = owner
        });
    }

    private InspectionMember Constructor(CS.ConstructorDeclarationSyntax constructor)
    {
        var parameters = constructor.ParameterList.Parameters.Select(CSharpType);

        return new InspectionMember
        {
            Node = constructor,
            Name = constructor.Identifier.ValueText,
            Parameters = $"({string.Join(", ", parameters)})"
        };
    }

    private InspectionMember BasicMethod(VB.MethodBlockSyntax block)
    {
        var header = block.SubOrFunctionStatement;
        var parameters = header.ParameterList?.Parameters.Select(BasicType) ?? [];

        return new InspectionMember
        {
            Node = block,
            Owner = (block.Parent as VB.TypeBlockSyntax)?.BlockStatement.Identifier.ValueText ?? string.Empty,
            Name = header.Identifier.ValueText,
            Parameters = $"({string.Join(", ", parameters)})"
        };
    }

    private InspectionMember CSharpMethod(CS.MethodDeclarationSyntax method)
    {
        var parameters = method.ParameterList.Parameters.Select(CSharpType);

        return new InspectionMember
        {
            Node = method,
            Owner = (method.Parent as CS.TypeDeclarationSyntax)?.Identifier.ValueText ?? string.Empty,
            Name = method.Identifier.ValueText,
            Parameters = $"({string.Join(", ", parameters)})"
        };
    }

    private string CSharpType(CS.ParameterSyntax parameter)
    {
        var modifiers = parameter.Modifiers
            .Select(token => token.Text)
            .Where(text => text is "in" or "ref" or "out");

        return $"{string.Join(" ", modifiers)} {parameter.Type}".Trim();
    }

    private string BasicType(VB.ParameterSyntax parameter)
    {
        var byRef = parameter.Modifiers.Any(token => token.Text.Equals("ByRef", StringComparison.OrdinalIgnoreCase));
        var type = parameter.AsClause?.Type
            .ToString()
            .ToUpperInvariant() ?? "OBJECT";

        return (byRef ? "ByRef " : "") + type + parameter.Identifier.ArrayBounds + parameter.Identifier.ArrayRankSpecifiers;
    }
}
