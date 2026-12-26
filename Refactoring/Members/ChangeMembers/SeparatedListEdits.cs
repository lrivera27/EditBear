using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public static class SeparatedListEdits
{
    public static RefactoringEdit RemoveItem<T>(this SeparatedSyntaxList<T> list, int index) where T : SyntaxNode
    {
        var start = index == 0 ? list[0].SpanStart : list[index - 1].Span.End;
        var end = index == 0 && list.Count > 1 ? list[1].SpanStart : list[index].Span.End;
        var span = TextSpan.FromBounds(start, end);

        return RefactoringEdit.Replace(list[index].SyntaxTree, span, "");
    }
}
