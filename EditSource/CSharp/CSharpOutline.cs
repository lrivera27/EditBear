using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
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
                var parsed = CSharpMethod.Parse(source, allowDirectives: true);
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

    internal static SourceEditContent InspectMember(string source, string name, bool constructor)
    {
        var parsed = CSharpMethod.Parse(source, allowDirectives: true);
        if (parsed.Node is not { } root)
        {
            return new SourceEditContent { Error = parsed.Error };
        }

        var selector = new MethodSelector(name);
        var members = Declarations(root);
        IEnumerable<MemberDeclarationSyntax> matches = constructor
            ? members.OfType<ConstructorDeclarationSyntax>().Where(candidate =>
                !candidate.Modifiers.Any(SyntaxKind.StaticKeyword)
                && candidate.Parent is TypeDeclarationSyntax owner
                && owner.Identifier.ValueText == candidate.Identifier.ValueText
                && selector.MatchesName(owner.Identifier.ValueText, candidate.Identifier.ValueText)
                && CSharpMethod.MatchesSignature(selector, candidate))
            : members.OfType<FieldDeclarationSyntax>().Where(field =>
                !selector.HasSignature && field.Parent is TypeDeclarationSyntax owner
                && field.Declaration.Variables.Any(variable => selector.MatchesName(owner.Identifier.ValueText, variable.Identifier.ValueText)));
        var choices = matches.Take(2).ToList();
        if (choices is not [var member])
        {
            var reason = choices.Count == 0 ? "not found" : "ambiguous";
            var hint = constructor ? "Use declared types, e.g. --constructor 'Store(int)'." : "Qualify the field, e.g. --field Store._id.";
            return new SourceEditContent { Error = $"'{name}' is {reason}. {hint}" };
        }

        const int maxCharacters = 4096;
        if (member is FieldDeclarationSyntax { Declaration.Variables.Count: > 1 } || member.Span.Length > maxCharacters)
        {
            return new SourceEditContent { Error = "Choose a single, smaller declaration or use --around with unique text." };
        }

        return new SourceEditContent { RemainingSource = member.ToString() };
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
        if (root.Members.FirstOrDefault() is GlobalStatementSyntax first)
        {
            var last = root.Members.OfType<GlobalStatementSyntax>().Last();
            var firstLine = first.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var lastLine = last.GetLocation().GetLineSpan().EndLinePosition.Line + 1;
            var statementRange = LineRange(firstLine, lastLine);
            lines.Add($"{statementRange} top-level statements");
        }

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
            var range = LineRange(start, end);
            var indent = new string(' ', depth * 2);
            lines.Add($"{indent}{range} {compact}");
        }

        return new SourceEditContent { RemainingSource = string.Join(Environment.NewLine, lines) };
    }

    private static string LineRange(int start, int end)
    {
        return start == end ? start.ToString() : $"{start}-{end}";
    }
}
