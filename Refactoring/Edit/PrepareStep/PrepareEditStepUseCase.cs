using EditBear.Editing;

namespace EditBear.Refactoring;

public class PrepareEditStepUseCase(EditSummary summary) : IUseCase<PrepareEditStepRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(PrepareEditStepRequest request)
    {
        // Limit replacements to requested files even though planning sees the full project
        var edit = request.Options;
        var paths = edit.Groups
            .SelectMany(group => group.Paths)
            .ToHashSet(SourcePaths.Comparer);
        var replacements = request.Plan.Changes
            .Where(change => paths.Contains(change.Path))
            .ToDictionary(change => change.Path, change => change.Text, SourcePaths.Comparer);

        if (replacements.Count != paths.Count)
            return new Result<RefactoringStepResult>.Failure("An edit must stay within the current source scope.");

        // Check formatting only after all dependent edits have been applied in memory
        var step = new RefactoringStepResult
        {
            Replacements = replacements,
            FormatPaths = edit.Format ? paths : [],
            Messages = summary.Messages(edit, request.Plan),
            Summary = [summary.Describe(edit, request.Plan)]
        };

        return new Result<RefactoringStepResult>.Success(step);
    }
}
