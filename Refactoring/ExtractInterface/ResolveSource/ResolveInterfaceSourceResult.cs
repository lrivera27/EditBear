using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveInterfaceSourceResult
{
    public required ClassDeclarationSyntax Declaration { get; set; }
    public required string Name { get; set; }
    public required string Destination { get; set; }
    public string? Namespace { get; set; }
}
