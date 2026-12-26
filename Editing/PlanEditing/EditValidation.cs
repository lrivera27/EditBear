using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class EditValidation
{
    public string? Validate(EditSource before, EditSource after, EditOperation op, List<TextChange> changes)
    {
        var comment = op.Option == "--replace-comment";
        var scoped = op.Selector != null;

        if (!before.Directives.SequenceEqual(after.Directives) && (scoped || !before.Basic))
            return "Cannot change preprocessor directives or conditional compilation.";

        if (comment)
            return ValidateComments(before, after);

        if (!scoped)
            return op.Member ? after.SyntaxError : null;

        if (after.SyntaxError != null)
            return $"syntax error: {after.SyntaxError}";

        if (op.Option is "--extract" or "--extract-lines")
            return null;

        var originalMethods = before.Methods.Select(method => method.Signature);
        var updatedMethods = after.Methods.Select(method => method.Signature);

        if (!originalMethods.SequenceEqual(updatedMethods))
            return "crosses a method boundary.";

        for (var i = 0; i < before.Methods.Count; i++)
        {
            var prior = before.Methods[i];
            var current = after.Methods[i];
            var delta = changes
                .Where(c => prior.Node.Span.Contains(c.Span))
                .Sum(c => (c.NewText?.Length ?? 0) - c.Span.Length);

            if (current.Node.Span.Length != prior.Node.Span.Length + delta)
                return "crosses a method boundary.";
        }

        return null;
    }

    private string? ValidateComments(EditSource before, EditSource after)
    {
        if (after.SyntaxError?.Contains("CS1035") == true)
            return after.SyntaxError;

        var originalCode = WithoutComments(before);
        var updatedCode = WithoutComments(after);

        if (before.Comments.Count != after.Comments.Count || !originalCode.SequenceEqual(updatedCode))
            return "changes text outside comments.";

        for (var i = 0; i < before.Comments.Count; i++)
        {
            var left = before.Comments[i];
            var right = after.Comments[i];

            if (left.RawKind != right.RawKind)
                return "changes comment delimiters.";

            if (right.ContainsDiagnostics && !left.ContainsDiagnostics)
                return "Invalid XML documentation.";
        }

        return null;
    }

    private IEnumerable<string> WithoutComments(EditSource source)
    {
        var start = 0;

        foreach (var comment in source.Comments)
        {
            yield return source.Text[start..comment.FullSpan.Start];

            start = comment.FullSpan.End;
        }

        yield return source.Text[start..];
    }
}
