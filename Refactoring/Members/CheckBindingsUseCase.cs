using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class CheckBindingsUseCase(MemberRelations relations)
{
    public Result<RefactoringPlan> Execute(RefactoringPlan plan, List<BindingCheck> checks)
    {
        foreach (var group in checks.GroupBy(c => c.Name.SyntaxTree).OrderBy(g => g.Key.FilePath))
        {
            var tree = plan.Updated[group.Key];
            var model = plan.Model(tree);
            var root = tree.GetRoot();
            foreach (var check in group.OrderBy(c => c.Name.SpanStart))
            {
                var start = plan.Position(group.Key, check.Name.SpanStart);
                var name = root.FindToken(start).Parent as SimpleNameSyntax;
                var actual = name == null ? null : relations.Resolve(model, name);
                if (check.Symbol is INamedTypeSymbol && actual is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
                {
                    actual = constructor.ContainingType.OriginalDefinition;
                }

                if (actual == null || Matches(plan, check.Symbol, actual))
                {
                    continue;
                }

                var line = name?.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                return new Result<RefactoringPlan>.Failure($"This would change binding at {tree.FilePath}:{line} for {check.Name}.");
            }
        }

        return new Result<RefactoringPlan>.Success(plan);
    }

    private bool Matches(RefactoringPlan plan, ISymbol before, ISymbol after)
    {
        var original = before.Locations.FirstOrDefault(l => l.IsInSource);
        if (original?.SourceTree is not SyntaxTree tree)
        {
            return before.ToDisplayString() == after.ToDisplayString();
        }

        var start = plan.Position(tree, original.SourceSpan.Start);
        return after.Locations.Any(l => l.SourceTree == plan.Updated[tree] && l.SourceSpan.Start == start);
    }
}
