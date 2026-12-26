using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery.Inspect;

public class ReadInspectionSourceUseCase : IUseCase<InspectionRequest, ReadInspectionSourceResult>
{
    public Result<ReadInspectionSourceResult> Execute(InspectionRequest request)
    {
        SourceText source;

        try
        {
            // Decode the requested file before attempting syntax analysis
            var bytes = File.ReadAllBytes(request.Path);
            source = DecodeSource(bytes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Result<ReadInspectionSourceResult>.Failure(error.Message);
        }

        // A file-wide excerpt can still be useful when the source has syntax errors
        if (request.Around != null && request.Names.Count == 0)
        {
            var textOnly = new ReadInspectionSourceResult { Text = source };

            return new Result<ReadInspectionSourceResult>.Success(textOnly);
        }

        // Parse the document once in its source language
        var basic = request.Path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var tree = basic ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();

        // Reject unsupported syntax before selecting members
        var syntaxError = ValidateSyntax(root, basic);

        if (syntaxError != null)
            return new Result<ReadInspectionSourceResult>.Failure(syntaxError);

        // Index only the declarations needed by this request
        var document = IndexDocument(request, source, root);

        return new Result<ReadInspectionSourceResult>.Success(document);
    }

    private SourceText DecodeSource(byte[] bytes)
    {
        Encoding encoding = bytes switch
        {
            [0xff, 0xfe, ..] => new UnicodeEncoding(false, true, true),
            [0xfe, 0xff, ..] => new UnicodeEncoding(true, true, true),
            _ => new UTF8Encoding(false, true)
        };
        var content = encoding
            .GetString(bytes)
            .TrimStart('\uFEFF');

        return SourceText.From(content);
    }

    private string? ValidateSyntax(SyntaxNode root, bool basic)
    {
        var hasErrors = root
            .GetDiagnostics()
            .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        if (hasErrors)
            return "Invalid source syntax.";

        var hasUnsupportedSeparator = basic && root
            .DescendantTrivia()
            .Any(IsUnsupportedSeparator);

        if (hasUnsupportedSeparator)
            return "Unsupported VB statement separator.";

        return null;
    }

    private bool IsUnsupportedSeparator(SyntaxTrivia trivia)
    {
        if (trivia.RawKind != (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.ColonTrivia)
            return false;

        var nextToken = trivia.Token.GetNextToken();

        return !nextToken.Text.Equals("Implements", StringComparison.OrdinalIgnoreCase);
    }

    private ReadInspectionSourceResult IndexDocument(InspectionRequest request, SourceText source, SyntaxNode root)
    {
        var outline = request.Outline ? Outline(root) : [];
        var members = request.Names.Count > 0 ? ReadMembers(root, request) : [];

        return new ReadInspectionSourceResult
        {
            Text = source,
            Root = root,
            Outline = outline.ToList(),
            Members = members.ToList()
        };
    }

    private IEnumerable<InspectionSection> Outline(SyntaxNode root)
    {
        var statements = root
            .ChildNodes()
            .OfType<CS.GlobalStatementSyntax>()
            .ToList();

        if (statements.Count > 0)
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
