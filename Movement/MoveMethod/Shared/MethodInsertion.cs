using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class MethodInsertion
{
    public TextChange Create(SelectMethodsResult selection)
    {
        var destination = selection.Destination;
        var newline = destination.SyntaxTree.Newline();
        var first = destination.Members.FirstOrDefault();
        var indent = Indentation(first) ?? (Indentation(destination) ?? "") + "    ";
        var group = selection.Methods.Select(method => Format(method, newline, indent));
        var insertion = string.Join(newline, group);
        var placed = Place(destination, selection.Offset, insertion, newline);
        var span = new TextSpan(selection.Offset, 0);

        return new TextChange(span, placed);
    }

    private string? Indentation(SyntaxNode? node)
    {
        if (node == null)
            return null;

        var text = node.SyntaxTree.GetText();
        var start = text.Lines.GetLineFromPosition(node.SpanStart).Start;
        var span = TextSpan.FromBounds(start, node.SpanStart);
        var prefix = text.ToString(span);

        return string.IsNullOrWhiteSpace(prefix) ? prefix : null;
    }

    private string Format(MethodDeclarationSyntax method, string newline, string indent)
    {
        var previous = Indentation(method) ?? "";
        var text = method.SyntaxTree.GetText();
        var literals = method
            .DescendantNodes()
            .Where(item => item is LiteralExpressionSyntax or InterpolatedStringExpressionSyntax)
            .Select(item => item.Span)
            .ToList();
        var result = new StringBuilder();
        var start = method.FullSpan.Start;

        while (start < method.FullSpan.End)
        {
            var line = text.Lines.GetLineFromPosition(start);
            var end = Math.Min(line.End, method.FullSpan.End);
            var span = TextSpan.FromBounds(start, end);
            var value = text.ToString(span);
            var literal = literals.Any(item => item.Start < start && start < item.End);
            var reindent = !literal && value.Length > 0;

            if (reindent && value.StartsWith(previous, StringComparison.Ordinal))
                value = indent + value[previous.Length..];

            var preserve = literals.Any(item => item.Contains(line.End));
            var lineBreak = TextSpan.FromBounds(line.End, line.EndIncludingLineBreak);
            var ending = preserve ? text.ToString(lineBreak) : newline;
            result
                .Append(value)
                .Append(ending);
            start = line.EndIncludingLineBreak;
        }

        return result
            .ToString()
            .TrimStart('\r', '\n')
            .TrimEnd() + newline;
    }

    private string Place(ClassDeclarationSyntax destination, int offset, string text, string newline)
    {
        var members = destination.Members;
        var separated = members
            .Skip(1)
            .Any(member => member
                .GetLeadingTrivia()
                .TakeWhile(item => item.IsKind(SyntaxKind.WhitespaceTrivia) || item.IsKind(SyntaxKind.EndOfLineTrivia))
                .Any(item => item.IsKind(SyntaxKind.EndOfLineTrivia)));

        if (!separated)
            return text;

        // Roslyn keeps the existing separator with the following member
        return offset == members[0].FullSpan.Start ? text + newline : newline + text;
    }
}
