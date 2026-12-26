using EditBear.Editing;

namespace EditBear.Refactoring;

public class CheckRefactoringUseCase(CompilerErrors diagnostics)
    : IUseCase<CheckRefactoringRequest, CheckRefactoringResult>
{
    public Result<CheckRefactoringResult> Execute(CheckRefactoringRequest request)
    {
        // Compare the final compilation with the original, allowing pre-existing errors
        var errors = diagnostics.Ordered(request.Project.Compilation);
        var problem = diagnostics.Compare(request.Original, errors);

        if (problem != null)
            return new Result<CheckRefactoringResult>.Failure(problem);

        // Only write files whose final contents differ from the original snapshot
        var changes = request.Project.Files
            .Where(file => file.Text != file.Original)
            .ToList();

        if (changes.Count == 0)
            return new Result<CheckRefactoringResult>.Failure("No changes planned.");

        // Check the final text of files selected by an edit --check-format step
        var formatting = new CheckFormattingRequest
        {
            Enabled = request.FormatPaths.Count > 0,
            Changes = changes
                .Where(file => request.FormatPaths.Contains(file.Path))
                .ToList()
        };
        var result = new CheckRefactoringResult { Changes = changes, Formatting = formatting };

        return new Result<CheckRefactoringResult>.Success(result);
    }
}
