using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public static class DependencySyntax
{
    public static string Indentation(this SyntaxNode node)
    {
        var text = node.SyntaxTree.GetText();
        var line = text.Lines.GetLineFromPosition(node.SpanStart);
        var prefix = line.ToString()[..(node.SpanStart - line.Start)];

        return string.IsNullOrWhiteSpace(prefix) ? prefix : "";
    }

    public static RefactoringEdit InsertItem<T>(
        this SyntaxNode list,
        SeparatedSyntaxList<T> items,
        int index,
        string text) where T : SyntaxNode
    {
        if (index < items.Count)
            return RefactoringEdit.Insert(list, items[index].SpanStart, text + ", ");

        var position = items.Count == 0 ? list.SpanStart + 1 : items.Last().Span.End;
        var prefix = items.Count == 0 ? "" : ", ";

        return RefactoringEdit.Insert(list, position, prefix + text);
    }
}
