using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class TypeReferenceRewrite(ResolveTypeMoveResult move)
{
    private const string CommentError = "Cannot replace a qualifier containing a comment.";

    public ResolveTypeMoveResult Move => move;

    public Result<TypeReferences> Analyze(SemanticModel model)
    {
        var uses = new TypeReferences();
        var root = model.SyntaxTree.GetCompilationUnitRoot();
        var moving = model.SyntaxTree == move.Source;

        if (moving && move.OldNamespace.Contains('/'))
            return new Result<TypeReferences>.Failure(CommentError);

        if (moving)
        {
            var space = root.Members
                .OfType<BaseNamespaceDeclarationSyntax>()
                .Single();
            uses.Changes.Add(new TextChange(space.Name.Span, move.NewNamespace));
        }

        var names = root
            .DescendantNodes(descendIntoTrivia: true)
            .OfType<SimpleNameSyntax>();

        foreach (var name in names)
        {
            var symbol = model.GetSymbolInfo(name).Symbol;

            if (symbol is INamespaceSymbol or null)
                continue;

            var type = symbol is INamedTypeSymbol named ? named : symbol.ContainingType;

            if (type == null)
                continue;

            if (!IsMoved(type))
            {
                uses.Dependencies.Add(type.ContainingAssembly.Name);
                uses.NeedsLegacy |= type.ContainingNamespace.ToDisplayString() == move.OldNamespace;

                continue;
            }

            uses.UsesTarget = true;
            var classReference = symbol is INamedTypeSymbol or IMethodSymbol { MethodKind: MethodKind.Constructor };

            if (name.Identifier.ValueText != move.ClassName || !classReference)
                continue;

            var prefix = Qualifier(name);

            if (prefix == null)
            {
                uses.NeedsImport = true;

                continue;
            }

            var original = prefix.ToString();

            if (original.Contains('/'))
                return new Result<TypeReferences>.Failure(CommentError);

            var qualifier = original.StartsWith("global::", StringComparison.Ordinal) ? "global::" : "";
            uses.Changes.Add(new TextChange(prefix.Span, qualifier + move.NewNamespace));
        }

        var imports = RewriteImports(root, uses);

        if (imports is not Result<List<TextChange>>.Success { Value: var edits })
            return imports.PropagateFailure<TypeReferences>();

        uses.Changes.AddRange(edits);

        return new Result<TypeReferences>.Success(uses);
    }

    private bool IsMoved(INamedTypeSymbol type)
    {
        if (type.Name != move.ClassName || type.ContainingAssembly.Name != move.Origin.Name)
            return false;

        return type.ContainingNamespace.ToDisplayString() == move.OldNamespace;
    }

    private SyntaxNode? Qualifier(SimpleNameSyntax name)
    {
        return name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            QualifiedCrefSyntax cref => cref.Container,
            NameMemberCrefSyntax { Parent: QualifiedCrefSyntax link } => link.Container,
            _ => null
        };
    }

    private Result<List<TextChange>> RewriteImports(CompilationUnitSyntax root, TypeReferences uses)
    {
        var edits = new List<TextChange>();
        var imports = root
            .DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .Where(item => item.Alias == null)
            .ToList();
        var legacy = imports.FirstOrDefault(item => item.Name?.ToString() == move.OldNamespace);
        var hasNew = imports.Any(item => item.Name?.ToString() == move.NewNamespace);
        var replaceLegacy = uses.UsesTarget && !uses.NeedsLegacy && !hasNew;

        if (replaceLegacy && legacy?.Name != null && move.OldNamespace.Contains('/'))
            return new Result<List<TextChange>>.Failure(CommentError);

        if (replaceLegacy && legacy?.Name != null)
        {
            edits.Add(new TextChange(legacy.Name.Span, move.NewNamespace));
            hasNew = true;
        }

        var moving = root.SyntaxTree == move.Source;
        var newline = root.SyntaxTree.Newline();
        var start = new TextSpan(0, 0);
        var addLegacy = moving && uses.NeedsLegacy && legacy == null;
        var addNew = !moving && uses.NeedsImport && !hasNew;

        if (addLegacy)
            edits.Add(new TextChange(start, $"using {move.OldNamespace};{newline}"));

        if (addNew)
            edits.Add(new TextChange(start, $"using {move.NewNamespace};{newline}"));

        return new Result<List<TextChange>>.Success(edits);
    }
}
