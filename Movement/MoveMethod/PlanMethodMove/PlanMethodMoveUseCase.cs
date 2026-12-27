using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class PlanMethodMoveUseCase(MethodInsertion insertion) : IUseCase<SelectMethodsResult, MovementPlan>
{
    public Result<MovementPlan> Execute(SelectMethodsResult selection)
    {
        // Check the complete insertion at the destination first
        var insert = insertion.Create(selection);
        var target = Replace(selection.Destination.SyntaxTree, [insert]);

        if (target is not Result<SourceChange>.Success { Value: var destination })
            return target.PropagateFailure<MovementPlan>();

        // Remove the original declarations with their attached trivia
        var removals = selection.Methods
            .Select(method => new TextChange(method.FullSpan, ""))
            .ToList();
        var original = Replace(selection.Methods[0].SyntaxTree, removals);

        if (original is not Result<SourceChange>.Success { Value: var source })
            return original.PropagateFailure<MovementPlan>();

        // Write the destination before the source
        var plan = new MovementPlan
        {
            Changes = [destination, source],
            MethodNames = selection.Methods
                .Select(method => method.Identifier.ValueText)
                .ToList()
        };

        return new Result<MovementPlan>.Success(plan);
    }

    private Result<SourceChange> Replace(SyntaxTree tree, List<TextChange> changes)
    {
        var text = tree
            .GetText()
            .WithChanges(changes);
        var root = tree
            .WithChangedText(text)
            .GetRoot();

        if (root.ContainsDiagnostics)
            return new Result<SourceChange>.Failure("Move would introduce syntax errors.");

        var change = new SourceChange { Path = tree.FilePath, Original = tree.ToString(), Text = text.ToString() };

        return new Result<SourceChange>.Success(change);
    }
}
