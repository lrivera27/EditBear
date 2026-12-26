using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ResolveImplementationMethodResult
{
    public required CSharpCompilation Compilation { get; set; }
    public required ClassDeclarationSyntax Target { get; set; }
    public required MethodDeclarationSyntax Method { get; set; }
}
