using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class Propagation
{
    public bool Multiple { get; set; }
    public bool Discover { get; set; }
    public List<ClassDeclarationSyntax> Models { get; set; } = [];
    public List<INamedTypeSymbol> Types { get; set; } = [];
    public List<SyntaxTree> Mappers { get; set; } = [];
    public Dictionary<string, string> Properties { get; } = [];
    public Dictionary<string, string> Overrides { get; } = [];
    public HashSet<string> Used { get; } = [];
    public int Mappings { get; set; }
}
