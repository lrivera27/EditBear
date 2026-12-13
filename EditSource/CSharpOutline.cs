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

    internal static SourceEditContent Inspect(string source, string? name)
    {
        if (name is not null)
        {
            return CSharpMethod.TryFind(source, name, out var method, out var message, forInspection: true)
                ? new SourceEditContent
                {
                    RemainingSource = method.ToString(),
                    FirstLine = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                }
                : new SourceEditContent { Error = message };
        }

        if (!CSharpMethod.TryParse(source, out var root, out var error, forInspection: true))
        {
            return new SourceEditContent { Error = error };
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
                BaseFieldDeclarationSyntax field => $"{field.Declaration.Type} {string.Join(", ", field.Declaration.Variables.Select(variable => variable.Identifier.Text))}",
                _ => string.Empty,
            };
            if (signature.Length == 0)
            {
                continue;
            }

            var span = member.GetLocation().GetLineSpan();
            var depth = member.Ancestors().OfType<TypeDeclarationSyntax>().Count();
            var compact = string.Join(" ", signature.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries));
            var start = span.StartLinePosition.Line + 1;
            var end = span.EndLinePosition.Line + 1;
            var range = start == end ? start.ToString() : $"{start}-{end}";
            lines.Add($"{new string(' ', depth * 2)}{range} {compact}");
        }

        return new SourceEditContent { RemainingSource = string.Join(Environment.NewLine, lines) };
    }
}
