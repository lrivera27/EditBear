using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class RefactoringEdit
{
    public required SyntaxTree Tree { get; set; }
    public required TextChange Change { get; set; }

    public static RefactoringEdit Replace(SyntaxNode node, string text) =>
        Replace(node.SyntaxTree, node.Span, text);

    public static RefactoringEdit Insert(SyntaxNode node, int start, string text)
    {
        var position = new TextSpan(start, 0);

        return Replace(node.SyntaxTree, position, text);
    }

    public static RefactoringEdit Replace(SyntaxTree tree, TextSpan span, string text)
    {
        return new RefactoringEdit { Tree = tree, Change = new TextChange(span, text) };
    }
}
