using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ParameterGroup
{
    public required IMethodSymbol Method { get; set; }
    public required MethodDeclarationSyntax Declaration { get; set; }
    public required int First { get; set; }
    public required string Type { get; set; }
    public required string Name { get; set; }
    public required List<string> Properties { get; set; }
    public required SourceChange File { get; set; }
}
