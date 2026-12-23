using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal class ConditionalSource
{
    private readonly HashSet<int> _uncheckedBranches = [];
    private readonly List<DirectiveTriviaSyntax> _original;
    private readonly List<DirectiveTriviaSyntax> _updated;

    public SyntaxTree Original { get; }
    public SyntaxTree Updated { get; }
    public bool HasUncheckedBranches => _uncheckedBranches.Count > 0;

    public ConditionalSource(SyntaxTree original, SyntaxTree updated)
    {
        Original = original;
        Updated = updated;
        _original = Directives(original);
        _updated = original == updated ? _original : Directives(updated);
        if (original != updated)
        {
            _uncheckedBranches = _original.OfType<BranchingDirectiveTriviaSyntax>()
                .Select(item => item.SpanStart).ToHashSet();
        }
    }

    public string Check(SyntaxTree before, SyntaxTree after)
    {
        if (HasSyntaxErrors(before) || before != after && HasSyntaxErrors(after))
        {
            return $"Review conditional compilation in '{before.FilePath}'. An alternate branch has syntax errors. No files written.";
        }

        // A disabled block can hide a directive inside a comment or multiline string
        var active = before == Original ? _original : Directives(before);
        if (!SamePositions(_original, active))
        {
            return DirectiveError();
        }

        if (before == after)
        {
            return string.Empty;
        }

        var planned = after == Updated ? _updated : Directives(after);
        if (!SamePositions(_updated, planned) || active.Count != planned.Count)
        {
            return DirectiveError();
        }

        for (var index = 0; index < active.Count; index++)
        {
            var directive = active[index];
            var change = planned[index];
            if (directive.RawKind != change.RawKind || directive.ToFullString() != change.ToFullString())
            {
                return DirectiveError();
            }

            if (directive is BranchingDirectiveTriviaSyntax { BranchTaken: true }
                && change is BranchingDirectiveTriviaSyntax { BranchTaken: true })
            {
                // Several configurations can cover the same branch
                lock (_uncheckedBranches)
                {
                    _uncheckedBranches.Remove(directive.SpanStart);
                }
            }
        }

        return string.Empty;
    }

    private static List<DirectiveTriviaSyntax> Directives(SyntaxTree tree)
    {
        return tree.GetRoot().DescendantTrivia().Where(item => item.IsDirective)
            .Select(item => item.GetStructure()).OfType<DirectiveTriviaSyntax>().ToList();
    }

    private static bool SamePositions(List<DirectiveTriviaSyntax> expected, List<DirectiveTriviaSyntax> actual)
    {
        return expected.Select(item => item.Span).SequenceEqual(actual.Select(item => item.Span));
    }

    private static bool HasSyntaxErrors(SyntaxTree tree)
    {
        return tree.GetDiagnostics().Any(item => item.Severity == DiagnosticSeverity.Error);
    }

    private string DirectiveError()
    {
        return $"Review conditional compilation in '{Original.FilePath}'. Keep preprocessor directives unchanged. No files written.";
    }
}
