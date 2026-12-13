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
        var wholeFile = new TextSpan(0, tree.Length);
        Add(tree, wholeFile, text);
    }

    public void Insert(SyntaxTree tree, int position, string text)
    {
        var insertion = new TextSpan(position, 0);
        Add(tree, insertion, text);
    }

    public void Add(SyntaxTree tree, TextSpan span, string text)
    {
        if (!Files.TryGetValue(tree, out var changes))
        {
            changes = [];
            Files.Add(tree, changes);
        }

        var change = new TextChange(span, text);
        changes.Add(change);
    }
}
