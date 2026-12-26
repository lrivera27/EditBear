using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class SelectMethodsResult
{
    public List<MethodDeclarationSyntax> Methods { get; set; } = [];
    public required ClassDeclarationSyntax Destination { get; set; }
    public int Offset { get; set; }
}
