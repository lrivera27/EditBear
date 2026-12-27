using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class PlanDependencyUseCase : IUseCase<PlanDependencyRequest, PlanDependencyResult>
{
    private const int FactoryCount = 8;

    public Result<PlanDependencyResult> Execute(PlanDependencyRequest request)
    {
        // Preserve the insertion order of declarations and calls at matching offsets
        var edits = request.Constructors.Edits
            .Concat(request.Calls.Edits)
            .ToList();

        // Translate each sampled construction to its position after all insertions
        var factories = request.Calls.Statements
            .Take(FactoryCount)
            .Select(statement => Location(statement, edits))
            .ToList();

        // Retain the total block and call counts independently of the sample limit
        var plan = new PlanDependencyResult
        {
            Signature = request.Constructors.Signature,
            Edits = edits,
            Factories = factories,
            FactoryBlocks = request.Calls.FactoryBlocks,
            Calls = request.Calls.Count
        };

        return new Result<PlanDependencyResult>.Success(plan);
    }

    private PlannedFactoryLocation Location(StatementSyntax statement, List<RefactoringEdit> edits)
    {
        var tree = statement.SyntaxTree;
        var offset = edits
            .Where(edit => edit.Tree == tree && edit.Change.Span.End <= statement.SpanStart)
            .Sum(edit => (edit.Change.NewText?.Length ?? 0) - edit.Change.Span.Length);

        return new PlannedFactoryLocation { Tree = tree, Start = statement.SpanStart + offset };
    }
}
