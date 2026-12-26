using EditBear.Writing;

namespace EditBear.Refactoring;

public class CompleteDependencyUseCase : IUseCase<CompleteDependencyRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(CompleteDependencyRequest request)
    {
        // Both files passed the snapshot check but may claim the same new path
        var report = request.Report;
        var dependency = report.Dependency;
        var fixture = request.Tests.Fixture;

        if (dependency != null && fixture != null && string.Equals(dependency.Path, fixture.Path, SourcePaths.Comparison))
            return new Result<RefactoringStepResult>.Failure($"Destination already exists: {fixture.Path}");

        // Keep new files, previews and actions in the order users requested them
        var created = new List<SourceChange>();
        var messages = new List<string>(report.Messages);
        messages.AddRange(request.Tests.Messages);
        var summary = new List<string> { report.Summary };

        if (dependency != null)
            created.Add(dependency);

        if (fixture != null)
        {
            created.Add(fixture);
            var name = Path.GetFileNameWithoutExtension(fixture.Path);
            summary.Add($"created {name}");
        }

        // Return one complete step for preview or application
        var result = new RefactoringStepResult
        {
            Edits = report.Edits,
            Created = created,
            Messages = messages,
            Summary = summary
        };

        return new Result<RefactoringStepResult>.Success(result);
    }
}
