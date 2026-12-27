using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class EditValidation
{
    private const string DirectiveChange = "Cannot change preprocessor directives or conditional compilation.";

    public string? Validate(EditSource before, EditSource after, EditOperation op, List<TextChange> changes)
    {
        var comment = op.Option == "--replace-comment";
        var scoped = op.Selector != null;

        if (scoped && !comment)
        {
            var extraction = op.Option is "--extract" or "--extract-lines";
            var ordered = changes
                .OrderBy(change => change.Span.Start)
                .ToList();

            return ValidateMethods(before, after, ordered, extraction);
        }

        if ((scoped || !before.Basic) && !before.Directives.SequenceEqual(after.Directives))
            return DirectiveChange;

        if (comment)
            return ValidateComments(before, after);

        return op.Member ? after.SyntaxError : null;
    }

    public string? ValidateMethods(EditSource before, EditSource after, List<TextChange> orderedChanges, bool extraction = false)
    {
        if (!before.Directives.SequenceEqual(after.Directives))
            return DirectiveChange;

        if (after.SyntaxError != null)
            return $"syntax error: {after.SyntaxError}";

        if (extraction)
            return null;

        return PreservesMethods(before.Methods, after.Methods, orderedChanges) ? null : "crosses a method boundary.";
    }

    private bool PreservesMethods(List<MethodTarget> before, List<MethodTarget> after, List<TextChange> ordered)
    {
        if (before.Count != after.Count)
            return false;

        // Methods are in source order, so earlier edits never need another scan
        var first = 0;

        for (var index = 0; index < before.Count; index++)
        {
            var prior = before[index];
            var current = after[index];

            if (prior.Signature != current.Signature)
                return false;

            var span = prior.Node.Span;
            first = FirstChangeAtOrAfter(ordered, first, span.Start);
            var expected = UpdatedLength(span, ordered, first);

            if (current.Node.Span.Length != expected)
                return false;
        }

        return true;
    }

    private int FirstChangeAtOrAfter(List<TextChange> changes, int index, int start)
    {
        while (index < changes.Count && changes[index].Span.Start < start)
        {
            index++;
        }

        return index;
    }

    private int UpdatedLength(TextSpan method, List<TextChange> changes, int first)
    {
        var length = method.Length;

        for (var index = first; index < changes.Count; index++)
        {
            var change = changes[index];

            if (change.Span.Start > method.End)
                break;

            if (method.Contains(change.Span))
                length += (change.NewText?.Length ?? 0) - change.Span.Length;
        }

        return length;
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
