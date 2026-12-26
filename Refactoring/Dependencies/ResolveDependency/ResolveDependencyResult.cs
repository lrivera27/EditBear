using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveDependencyResult
{
    public required Dictionary<INamedTypeSymbol, ClassDeclarationSyntax> Targets { get; set; }
    public required string Type { get; set; }
    public required string Name { get; set; }
    public SourceChange? Created { get; set; }
}
