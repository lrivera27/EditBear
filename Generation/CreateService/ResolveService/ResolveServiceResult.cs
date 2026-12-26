using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ResolveServiceResult
{
    public required ServiceRegistration Example { get; set; }
    public List<string> Dependencies { get; set; } = [];
    public string? Contract { get; set; }
    public ClassDeclarationSyntax? Consumer { get; set; }
}
