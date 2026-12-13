using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.EditSource;

internal class SyntaxSelection<TNode> where TNode : CSharpSyntaxNode
{
    public TNode? Node { get; set; }
    public string Error { get; set; } = string.Empty;
}
