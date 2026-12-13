using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal class SourceChanges
{
    public Dictionary<SyntaxTree, List<TextChange>> Files { get; } = [];

    public void Replace(SyntaxToken token, string text)
    {
        Add(token.SyntaxTree!, token.Span, text);
    }

    public void Replace(SyntaxTree tree, string text)
    {
        Add(tree, new TextSpan(0, tree.Length), text);
    }

    public void Insert(SyntaxTree tree, int position, string text)
    {
        Add(tree, new TextSpan(position, 0), text);
    }

    public void Add(SyntaxTree tree, TextSpan span, string text)
    {
        if (!Files.TryGetValue(tree, out var changes))
        {
            changes = [];
            Files.Add(tree, changes);
        }

        changes.Add(new TextChange(span, text));
    }
}
