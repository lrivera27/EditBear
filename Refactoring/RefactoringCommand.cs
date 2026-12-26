using EditBear.Writing;
using System.Diagnostics;

namespace EditBear.Refactoring;

public class RefactoringCommand(
    TextWriter output,
    TextWriter error,
    List<string> references,
    bool includeSummary,
    LoadRefactoringUseCase load,
    RefactoringOrchestrator refactoringOrchestrator,
    SourceWriter writer,
    ChangeReport report)
{
    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            if (arguments.Count < 3 || arguments[^1] is not ("--apply" or "--preview"))
            {
                return Fail("Invalid refactoring. Specify --apply or --preview.");
            }

            var apply = arguments[^1] == "--apply";
            var options = arguments[..^1];
            var directory = ".";
            if (options.Count >= 3 && options[^2] == "--root")
            {
                directory = options[^1];
                options = options[..^2];
            }

            var loaded = load.Execute(references, directory, apply);

            if (loaded is not Result<RefactoringPlan>.Success { Value: var plan })
            {
                error.WriteLine(((Result<RefactoringPlan>.Failure)loaded).Error);

                return 1;
            }

            var result = refactoringOrchestrator.Orchestrate(plan, options);

            if (result is Result<RefactoringPlan>.Failure failure)
            {
                return Fail(failure.Error);
            }

            var changes = plan.Files.Where(f => f.Text != f.Original).ToList();
            if (changes.Count == 0)
            {
                return Fail("No changes planned.");
            }

            var writeError = apply ? writer.Apply(changes) : null;
            if (writeError != null)
            {
                error.WriteLine(writeError);
                return 1;
            }

            Report(plan, changes, timer.Elapsed);
            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Fail(string message)
    {
        var usage = message.StartsWith("Invalid refactoring.") || message.StartsWith("Could not find C# member");
        error.WriteLine(usage ? message : $"{message} No files written.");
        return 1;
    }

    private void Report(RefactoringPlan plan, List<SourceChange> changes, TimeSpan duration)
    {
        foreach (var line in plan.Messages.Where(message => !includeSummary || !plan.Apply || !message.StartsWith("Planned ")))
        {
            output.WriteLine(line);
        }

        var paths = changes.Select(change => Path.GetRelativePath(plan.Root, change.Path)).ToList();
        var listing = report.Paths(paths, !plan.Apply, includeSummary && plan.Apply);
        foreach (var line in listing)
        {
            output.WriteLine(line);
        }

        if (!plan.Apply)
        {
            return;
        }

        var files = changes.Count == 1 ? "file" : "files";
        if (!includeSummary)
        {
            output.WriteLine($"Verified {changes.Count} written {files} against the plan.");
            return;
        }

        if (includeSummary)
        {
            var action = string.Join(", ", plan.Summary);
            var summary = report.Summary(action, changes.Count, duration);
            output.WriteLine(summary);
        }
    }
}
