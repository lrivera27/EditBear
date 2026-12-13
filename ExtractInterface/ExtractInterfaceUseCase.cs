using System.Text.RegularExpressions;
using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ExtractInterface;

internal class ExtractInterfaceUseCase
{
    public FileEditResult Execute(string sourcePath, string name, bool preview)
    {
        var request = new FileExtractionRequest
        {
            SourcePath = sourcePath,
            DeclarationKind = "interface",
            Names = [name],
        };
        var plan = new PlanFileExtractionUseCase().Execute(request, source => Extract(source, name));
        return new ApplyFileEditsUseCase().Execute([plan], preview);
    }

    private static SourceEditContent Extract(string source, string name)
    {
        if (!CSharpMethod.TryParse(source, out var root, out var error))
        {
            return new SourceEditContent { Error = error };
        }

        if (root.Members is not [BaseNamespaceDeclarationSyntax { Members: [ClassDeclarationSyntax model] } scope]
            || !model.Modifiers.Any(SyntaxKind.PublicKeyword) || model.BaseList != null
            || model.Modifiers.Any(token => !token.IsKind(SyntaxKind.PublicKeyword) && !token.IsKind(SyntaxKind.SealedKeyword))
            || model.TypeParameterList != null || model.ParameterList != null)
        {
            return new SourceEditContent { Error = "Choose one public, non-generic class in a namespace without inheritance." };
        }

        if (!Regex.IsMatch(name, @"\A[A-Z][A-Za-z0-9_]*\z")
            || root.DescendantTokens().Any(token => token.ValueText == name && token.IsKind(SyntaxKind.IdentifierToken)))
        {
            return new SourceEditContent { Error = "Choose an unused interface name starting with an uppercase letter." };
        }

        var properties = model.Members.OfType<PropertyDeclarationSyntax>()
            .Where(property => property.Modifiers.Any(SyntaxKind.PublicKeyword) && !property.Modifiers.Any(SyntaxKind.StaticKeyword));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name };
        var declarations = new List<string>();
        foreach (var property in properties)
        {
            var contract = property.WithModifiers(default).WithInitializer(null);
            if (!PropertyTypes.SupportsInterfaceProperty(contract) || !names.Add(property.Identifier.ValueText)
                || !Regex.IsMatch(property.Identifier.Text, @"\A@?[A-Za-z][A-Za-z0-9_]*\z"))
            {
                return new SourceEditContent { Error = "Use distinct public primitive auto-properties with get or get/set only." };
            }

            var access = property.AccessorList!.Accessors.Count == 1 ? "get;" : "get; set;";
            declarations.Add($"    {property.Type} {property.Identifier} {{ {access} }}");
        }

        if (declarations.Count == 0)
        {
            return new SourceEditContent { Error = "Choose a class with public instance properties." };
        }

        var newline = FileContent.GetLineBreak(source);
        var space = string.Concat(scope.Name.DescendantTokens().Select(token => token.Text));
        var lines = new List<string> { $"namespace {space};", string.Empty, $"public interface {name}", "{" };
        lines.AddRange(declarations);
        lines.Add("}");
        return new SourceEditContent
        {
            RemainingSource = source.Insert(model.Identifier.Span.End, $" : {name}"),
            Sources = { [name] = string.Join(newline, lines) + newline },
        };
    }
}
