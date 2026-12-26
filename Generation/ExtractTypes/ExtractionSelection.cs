using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

internal class ExtractionSelection
{
    public List<BaseTypeDeclarationSyntax> Declarations { get; set; } = [];
    public string? Error { get; set; }
}
