using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolvePropagationResult
{
    public List<PropagationModel> Models { get; set; } = [];
    public Dictionary<string, VariableDeclarationSyntax> Properties { get; set; } = [];
    public List<SyntaxTree> Mappers { get; set; } = [];
    public Dictionary<string, string> Overrides { get; set; } = [];
    public bool Discover { get; set; }
    public bool Multiple { get; set; }
}
