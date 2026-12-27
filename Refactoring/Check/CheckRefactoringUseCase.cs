using EditBear.Editing;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class CheckRefactoringUseCase(CompilerErrors diagnostics)
    : IUseCase<CheckRefactoringRequest, CheckRefactoringResult>
{
    public Result<CheckRefactoringResult> Execute(CheckRefactoringRequest request)
    {
        // Compare each final project with its own baseline in dependency order
        var problem = CheckProjects(request);

        if (problem != null)
            return new Result<CheckRefactoringResult>.Failure(problem);

        // Only write files whose final contents differ from the original snapshot
        var changes = request.Project.Files
            .Where(file => file.Text != file.Original)
            .ToList();

        if (changes.Count == 0)
            return new Result<CheckRefactoringResult>.Failure("No changes planned.");

        // Every conditional configuration must agree on the exact edits
        if (request.Expected != null && !SameChanges(request.Expected, changes))
            return new Result<CheckRefactoringResult>.Failure("Review conditional compilation. The proposed changes differ across configurations.");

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

    private string? CheckProjects(CheckRefactoringRequest request)
    {
        var projects = request.Project.Compilations;

        if (projects.Count != request.Original.Count)
            return "The set of projects changed during refactoring.";

        for (var index = 0; index < projects.Count; index++)
        {
            var errors = diagnostics.Ordered(projects[index]);
            var problem = diagnostics.Compare(request.Original[index], errors);

            if (problem != null)
                return problem;
        }

        return null;
    }

    private bool SameChanges(List<SourceChange> expected, List<SourceChange> actual)
    {
        if (expected.Count != actual.Count)
            return false;

        for (var index = 0; index < actual.Count; index++)
        {
            var original = expected[index];
            var proposed = actual[index];

            if (original.Path != proposed.Path || original.Text != proposed.Text)
                return false;
        }

        return true;
    }
}
