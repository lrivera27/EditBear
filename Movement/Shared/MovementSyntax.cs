using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public static class MovementSyntax
{
    public static string? FirstError(this CSharpCompilation compilation)
    {
        var diagnostic = compilation
            .GetDiagnostics()
            .FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);

        return diagnostic?.ToString();
    }

    public static string Newline(this SyntaxTree tree) => tree
        .ToString()
        .Contains("\r\n") ? "\r\n" : "\n";

    public static string NamespaceName(this TypeDeclarationSyntax declaration)
    {
        var parts = declaration
            .Ancestors()
            .OfType<BaseNamespaceDeclarationSyntax>()
            .Reverse()
            .Select(item => item.Name.ToString());

        return string.Join(".", parts);
    }
}
