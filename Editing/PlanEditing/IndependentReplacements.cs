using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Editing;

public class IndependentReplacements(EditSource source, EditValidation validation)
{
    private const int MinimumBatch = 2;
    private const string LineBreaks = "\r\n\v\f\u0085\u2028\u2029";

    public IndependentReplacementsResult? PlanPrefix(List<EditOperation> operations, int index, int previous)
    {
        if (operations.Count < MinimumBatch)
            return null;

        // Stop before the first dependent edit so its selector sees the updated source
        var selection = new MethodSelection(source, indexNames: true);
        var seen = new HashSet<MethodTarget>();
        var changes = new List<TextChange>();
        var steps = new List<EditStep>();

        foreach (var operation in operations.TakeWhile(Eligible))
        {
            var selected = selection.Select(operation, index);

            if (selected is not Result<List<MethodTarget>>.Success { Value: [var method] } || !seen.Add(method))
                break;

            var literal = new LiteralEdit(source, operation, index);
            var planned = literal.Plan(method);

            if (planned is not Result<List<TextChange>>.Success { Value: var replacements })
                break;

            changes.AddRange(replacements);
            steps.Add(new EditStep
            {
                Operation = operation,
                Path = source.Path,
                Number = previous + steps.Count + 1,
                Count = replacements.Count
            });
        }

        if (steps.Count < MinimumBatch)
            return null;

        // Translated token positions depend on source order, even for requests in reverse
        var ordered = changes
            .OrderBy(change => change.Span.Start)
            .ToList();
        var updated = source.WithChanges(ordered);

        if (validation.ValidateMethods(source, updated, ordered) != null)
            return null;

        if (!PreservesTokens(updated.Root, ordered))
            return null;

        return new IndependentReplacementsResult { Updated = updated, Steps = steps };
    }

    private bool Eligible(EditOperation operation)
    {
        if (operation.Option != "--replace" || operation.Selector == null || operation.Pattern)
            return false;

        // An earlier edit can change which line ending later operands inherit
        var multiline = operation.Values.Any(value => value
            .AsSpan()
            .ContainsAny(LineBreaks));

        if (multiline)
            return false;

        var original = TokenKind(operation.Values[0]);

        return original != null && original == TokenKind(operation.Values[1]);
    }

    private int? TokenKind(string text)
    {
        var token = source.Basic
            ? Microsoft.CodeAnalysis.VisualBasic.SyntaxFactory.ParseToken(text)
            : Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ParseToken(text);

        if (token.ContainsDiagnostics || token.Span.Length != text.Length)
            return null;

        return token.RawKind;
    }

    private bool PreservesTokens(SyntaxNode updated, List<TextChange> changes)
    {
        var shift = 0;

        foreach (var change in changes)
        {
            if (string.IsNullOrEmpty(change.NewText))
                return false;

            var before = source.Root.FindToken(change.Span.Start);

            if (before.Span != change.Span || !SimpleToken(before))
                return false;

            var expected = new TextSpan(change.Span.Start + shift, change.NewText.Length);
            var after = updated.FindToken(expected.Start);

            var sameToken = after.Span == expected && before.RawKind == after.RawKind;
            var sameRole = before.Parent?.RawKind == after.Parent?.RawKind;

            if (!sameToken || !sameRole)
                return false;

            shift += expected.Length - change.Span.Length;
        }

        return true;
    }

    private bool SimpleToken(SyntaxToken token) =>
        token.Parent is CS.LiteralExpressionSyntax or VB.LiteralExpressionSyntax or CS.IdentifierNameSyntax or VB.IdentifierNameSyntax;
}
