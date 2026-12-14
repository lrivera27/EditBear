using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class SyntaxSelection<TNode> where TNode : SyntaxNode
{
    public TNode? Node { get; set; }
    public string Error { get; set; } = string.Empty;
}
