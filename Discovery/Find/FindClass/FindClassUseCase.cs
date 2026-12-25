using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Discovery;

public class FindClassUseCase
{
    public List<int> Execute(string source, string name)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        return root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Where(declaration => declaration.Identifier.ValueText == name)
            .Select(declaration => declaration.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1)
            .ToList();
    }
}
