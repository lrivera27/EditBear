using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class ReadClassesResult
{
    public required ClassDeclarationSyntax Source { get; set; }
    public required ClassDeclarationSyntax Destination { get; set; }
}
