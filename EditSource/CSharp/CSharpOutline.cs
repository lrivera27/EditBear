using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal static class CSharpOutline
{
    internal static IEnumerable<MemberDeclarationSyntax> Declarations(CompilationUnitSyntax root)
    {
        return root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
            .OfType<MemberDeclarationSyntax>();
    }

    internal static IEnumerable<SourceEditContent> Inspect(string source, List<string?> selectors)
    {
        CompilationUnitSyntax? root = null;
        foreach (var name in selectors.DefaultIfEmpty())
        {
            if (name is not null && string.IsNullOrWhiteSpace(name))
            {
                yield return new SourceEditContent { Error = MethodSelector.MissingName };
                yield break;
            }

            if (root == null)
            {
                var parsed = CSharpMethod.Parse(source, forInspection: true);
                root = parsed.Node;
                if (root == null)
                {
                    yield return new SourceEditContent { Error = parsed.Error };
                    yield break;
                }
            }

            yield return Inspect(root, name);
        }
    }

    private static string FieldSignature(BaseFieldDeclarationSyntax field)
    {
        var names = field.Declaration.Variables.Select(variable => variable.Identifier.Text);
        return $"{field.Declaration.Type} {string.Join(", ", names)}";
    }

    private static SourceEditContent Inspect(CompilationUnitSyntax root, string? name)
    {
        if (name is not null)
        {
            var lookup = CSharpMethod.Find(root, name);
            return lookup.Node is { } method
                ? new SourceEditContent
                {
                    RemainingSource = method.ToString(),
                    FirstLine = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                }
                : new SourceEditContent { Error = lookup.Error };
        }

        var lines = new List<string>();
        foreach (var member in Declarations(root))
        {
            var signature = member switch
            {
                TypeDeclarationSyntax type => $"{type.Keyword} {type.Identifier}{type.TypeParameterList}{type.BaseList}",
                EnumDeclarationSyntax type => $"enum {type.Identifier}",
                MethodDeclarationSyntax method => $"{method.ReturnType} {method.Identifier}{method.TypeParameterList}{method.ParameterList}",
                ConstructorDeclarationSyntax constructor => $"{constructor.Identifier}{constructor.ParameterList}",
                PropertyDeclarationSyntax property => $"{property.Type} {property.Identifier}",
                BaseFieldDeclarationSyntax field => FieldSignature(field),
                _ => string.Empty,
            };
            if (signature.Length == 0)
            {
                continue;
            }

            var span = member.GetLocation().GetLineSpan();
            var depth = member.Ancestors().OfType<TypeDeclarationSyntax>().Count();
            var signatureLines = signature.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries);
            var compact = string.Join(" ", signatureLines);
            var start = span.StartLinePosition.Line + 1;
            var end = span.EndLinePosition.Line + 1;
            var range = start == end ? start.ToString() : $"{start}-{end}";
            var indent = new string(' ', depth * 2);
            lines.Add($"{indent}{range} {compact}");
        }

        return new SourceEditContent { RemainingSource = string.Join(Environment.NewLine, lines) };
    }
}
