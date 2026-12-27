using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class CheckBindingsUseCase(MemberRelations relations) : IUseCase<CheckBindingsRequest, RefactoringProject>
{
    public Result<RefactoringProject> Execute(CheckBindingsRequest request)
    {
        // Check references in file and source order so the first error is deterministic
        var update = request.Update;
        var groups = request.Checks
            .GroupBy(check => check.Name.SyntaxTree)
            .OrderBy(group => group.Key.FilePath);

        foreach (var group in groups)
        {
            // Resolve tracked names against the revised file's semantic model
            var error = CheckFile(update, group);

            if (error != null)
                return new Result<RefactoringProject>.Failure(error);
        }

        return new Result<RefactoringProject>.Success(update.Project);
    }

    private string? CheckFile(UpdateCompilationResult update, IGrouping<SyntaxTree, BindingCheck> group)
    {
        var tree = update.Updated[group.Key];
        var model = update.Project.Model(tree);
        var root = tree.GetRoot();

        foreach (var check in group.OrderBy(c => c.Name.SpanStart))
        {
            var start = Position(update, group.Key, check.Name.SpanStart);
            var token = root.FindToken(start);
            var name = token.Parent as SimpleNameSyntax;
            var actual = name == null ? null : relations.Resolve(model, name);

            if (check.Symbol is INamedTypeSymbol && actual is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
                actual = constructor.ContainingType.OriginalDefinition;

            // A constant pattern can become a discard without a compiler diagnostic
            if (actual == null && check.Symbol is not IFieldSymbol { IsConst: true })
                continue;

            if (actual != null && Matches(update, check.Symbol, actual))
                continue;

            var line = token
                .GetLocation()
                .GetLineSpan().StartLinePosition.Line + 1;

            return $"This would change binding at {tree.FilePath}:{line} for {check.Name}.";
        }

        return null;
    }

    private int Position(UpdateCompilationResult update, SyntaxTree tree, int start)
    {
        if (!update.Edits.TryGetValue(tree, out var changes))
            return start;

        var shift = changes
            .Where(change => change.Span.End <= start)
            .Sum(change => (change.NewText?.Length ?? 0) - change.Span.Length);

        return start + shift;
    }

    private bool Matches(UpdateCompilationResult update, ISymbol before, ISymbol after)
    {
        var original = before.Locations.FirstOrDefault(l => l.IsInSource);

        if (original?.SourceTree is not SyntaxTree tree)
            return before.ToDisplayString() == after.ToDisplayString();

        var start = Position(update, tree, original.SourceSpan.Start);

        return after.Locations.Any(l => l.SourceTree == update.Updated[tree] && l.SourceSpan.Start == start);
    }
}
