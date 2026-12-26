using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

internal class ReadExtractionSourceResult
{
    public string Path { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public FileScopedNamespaceDeclarationSyntax? Scope { get; set; }
    public string? Error { get; set; }
}
