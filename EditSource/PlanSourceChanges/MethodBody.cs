using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.EditSource;

internal class MethodBody(bool isVisualBasic, EditedTree? file = null)
{
    // Reuse only the last verified declaration for this exact source and selector
    private string? _verifiedSource;
    private string? _verifiedName;
    private SyntaxSelection<SyntaxNode>? _verifiedMethod;

    internal SourceEditContent Edit(
        string source,
        string name,
        Func<string, int, SyntaxNode, SourceEditContent> edit,
        Func<SyntaxNode, string?>? verify = null)
    {
        var sameScope = ReferenceEquals(source, _verifiedSource) && name == _verifiedName;
        var lookup = sameScope && _verifiedMethod != null ? _verifiedMethod : Find(source, name);
        if (lookup.Node is not { } method)
        {
            return new SourceEditContent { Error = lookup.Error };
        }

        var span = GetSpan(method);
        var body = source[span.Start..span.End];
        var change = edit(body, span.Start, method);
        if (change.Error.Length > 0)
        {
            return change;
        }

        var prefix = source.AsSpan(0, span.Start);
        var suffix = source.AsSpan(span.End);
        var edited = string.Concat(prefix, change.RemainingSource, suffix);
        var revised = Find(edited, name);
        if (revised.Node is not { } updated)
        {
            return new SourceEditContent { Error = revised.Error };
        }

        var delta = edited.Length - source.Length;
        var error = BoundaryError(method, updated, delta) ?? verify?.Invoke(updated);
        if (error != null)
        {
            return new SourceEditContent { Error = error };
        }

        _verifiedSource = edited;
        _verifiedName = name;
        _verifiedMethod = revised;
        return new SourceEditContent { RemainingSource = edited };
    }

    // Keep the original terminator, including the line boundary before End Sub/Function
    internal static string? BoundaryError(SyntaxNode method, SyntaxNode updated, int delta)
    {
        if (updated.Span.End != method.Span.End + delta
            || updated is MethodBlockBaseSyntax && GetSpan(updated).End != GetSpan(method).End + delta)
        {
            return "The change would cross the method boundary.";
        }

        if (!method.ContainsDirectives && !updated.ContainsDirectives)
        {
            return null;
        }

        var originalDirectives = Directives(method);
        var updatedDirectives = Directives(updated);
        return originalDirectives.SequenceEqual(updatedDirectives)
            ? null
            : "Keep preprocessor directives unchanged in a method edit.";
    }

    private SyntaxSelection<SyntaxNode> Find(string source, string name)
    {
        if (isVisualBasic)
        {
            return VisualBasicMethod.Find(source, name);
        }

        var method = CSharpMethod.Find(source, name, file);
        return new SyntaxSelection<SyntaxNode> { Node = method.Node, Error = method.Error };
    }

    internal static TextSpan GetSpan(SyntaxNode method)
    {
        if (method is MethodDeclarationSyntax { Body: { } body })
        {
            return TextSpan.FromBounds(body.OpenBraceToken.Span.End, body.CloseBraceToken.SpanStart);
        }

        if (method is MethodDeclarationSyntax { ExpressionBody: { } arrow })
        {
            return arrow.Expression.Span;
        }

        // VB declarations can span several lines, including Implements or Handles
        var block = (MethodBlockBaseSyntax)method;
        var lines = block.SyntaxTree.GetText().Lines;
        var start = lines.GetLineFromPosition(block.BlockStatement.Span.End).EndIncludingLineBreak;
        var end = lines.GetLineFromPosition(block.EndBlockStatement.SpanStart).Start;
        return TextSpan.FromBounds(start, end);
    }

    private static IEnumerable<string> Directives(SyntaxNode method)
    {
        return method.DescendantTrivia().Where(trivia => trivia.IsDirective).Select(trivia => trivia.ToFullString());
    }
}
