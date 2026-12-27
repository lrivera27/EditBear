using System.Diagnostics;
using EditBear.Editing;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class RefactoringCommand(
    TextWriter output,
    TextWriter error,
    bool includeSummary,
    ParseRefactoringArgumentsUseCase parseArguments,
    LoadRefactoringUseCase load,
    EditRefactoringOrchestrator editRefactoringOrchestrator,
    MemberOrchestrator memberOrchestrator,
    DependencyOrchestrator dependencyOrchestrator,
    PropagateOrchestrator propagateOrchestrator,
    AddUsingOrchestrator addUsingOrchestrator,
    ExtractInterfaceOrchestrator extractInterfaceOrchestrator,
    AdvanceRefactoringOrchestrator advanceRefactoringOrchestrator,
    CheckRefactoringOrchestrator checkRefactoringOrchestrator,
    ApplyRefactoringUseCase applyRefactoring,
    ChangeReport report)
{
    private const int Success = 0;
    private const int Failure = 1;

    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            // Select the source root and one final mode for all steps
            var parsed = parseArguments.Execute(arguments);

            if (parsed is not Result<ParseRefactoringArgumentsResult>.Success { Value: var request })
                return ReportFailure(parsed);

            // Retain the initial compilation for the final diagnostic comparison
            var loaded = load.Execute(request.Root);

            if (loaded is not Result<RefactoringProject>.Success { Value: var original })
                return ReportFailure(loaded);

            var project = original;
            var messages = new List<string>();
            var summary = new List<string>();
            var formatPaths = new HashSet<string>(SourcePaths.Comparer);

            foreach (var operation in request.Steps)
            {
                var input = new RefactoringStepRequest
                {
                    Project = project,
                    Arguments = operation,
                    Apply = request.Apply
                };

                // Resolve each operation against the preceding step's project
                var planned = PlanStep(input);

                if (planned is not Result<RefactoringStepResult>.Success { Value: var step })
                    return ReportPlanningFailure(planned);

                var advance = new AdvanceRefactoringRequest { Project = project, Step = step };

                // Check updated bindings before advancing to the next step
                var advanced = advanceRefactoringOrchestrator.Orchestrate(advance);

                if (advanced is not Result<RefactoringProject>.Success { Value: var next })
                    return ReportPlanningFailure(advanced);

                project = next;
                messages.AddRange(step.Messages);
                summary.AddRange(step.Summary);
                formatPaths.UnionWith(step.FormatPaths);
            }

            var validation = new CheckRefactoringRequest
            {
                Original = original.Compilation,
                Project = project,
                FormatPaths = formatPaths
            };

            // Check the combined replacements before touching the filesystem
            var checkedPlan = checkRefactoringOrchestrator.Orchestrate(validation);

            if (checkedPlan is not Result<CheckRefactoringResult>.Success { Value: var plan })
                return ReportPlanningFailure(checkedPlan);

            if (!request.Apply)
                return Preview(project.Root, messages, plan.Changes);

            // Write each changed file once and verify its planned bytes
            var written = applyRefactoring.Execute(plan.Changes);

            if (written is Result<List<WriteOutcome>>.Failure failure)
                return ReportWriteFailure(project.Root, failure);

            return Report(project.Root, messages, summary, plan.Changes, timer.Elapsed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private Result<RefactoringStepResult> PlanStep(RefactoringStepRequest request)
    {
        return request.Arguments switch
        {
            [] => new Result<RefactoringStepResult>.Failure("Invalid refactoring step."),
            ["edit", ..] => Edit(request),
            // Resolve declarations, signatures and call sites together
            ["rename" or "change-signature" or "change-calls", ..] => memberOrchestrator.Orchestrate(request),
            // Wire constructors and their callers
            ["add-dependency" or "inject", ..] => dependencyOrchestrator.Orchestrate(request),
            // Add properties to both models and their projections
            ["propagate", ..] => propagateOrchestrator.Orchestrate(request),
            // Resolve a missing type against the current diagnostics
            ["add-using", ..] => addUsingOrchestrator.Orchestrate(request),
            // Add an interface and update its implementing class
            ["extract-interface", ..] => extractInterfaceOrchestrator.Orchestrate(request),
            _ => new Result<RefactoringStepResult>.Failure("Invalid refactoring operation.")
        };
    }

    private Result<RefactoringStepResult> Edit(RefactoringStepRequest request)
    {
        var mode = request.Apply ? "--apply" : "--preview";
        var input = new ParseEditingRequest
        {
            Arguments = [.. request.Arguments, mode],
            Root = request.Project.Root,
            PlannedPaths = request.Project.Files
                .Where(file => file.Original == null)
                .Select(file => file.Path)
                .ToList()
        };
        var edit = new EditRefactoringRequest { Input = input, Sources = request.Project.Files };

        // Use the standalone edit planner with the latest in-memory sources
        return editRefactoringOrchestrator.Orchestrate(edit);
    }

    private int ReportPlanningFailure<T>(Result<T> result) where T : notnull
    {
        if (result is not Result<T>.Failure failure)
            throw new UnreachableException();

        var message = failure.Error;
        var usage = message.StartsWith("Invalid refactoring.") || message.StartsWith("Could not find C# member");
        error.WriteLine(usage ? message : $"{message} No files written.");

        return Failure;
    }

    private int ReportWriteFailure(string root, Result<List<WriteOutcome>>.Failure failure)
    {
        var details = report.WriteDetails(root, failure.PartialResult);

        foreach (var line in details)
        {
            output.WriteLine(line);
        }

        return ReportFailure(failure);
    }

    private int ReportFailure<T>(Result<T> result) where T : notnull
    {
        if (result is not Result<T>.Failure failure)
            throw new UnreachableException();

        error.WriteLine(failure.Error);

        return Failure;
    }

    private int Preview(string root, List<string> messages, List<SourceChange> changes)
    {
        WriteDetails(root, messages, changes, preview: true);

        return Success;
    }

    private int Report(
        string root,
        List<string> messages,
        List<string> summary,
        List<SourceChange> changes,
        TimeSpan duration)
    {
        WriteDetails(root, messages, changes, preview: false);

        if (!includeSummary)
        {
            var files = changes.Count == 1 ? "file" : "files";
            output.WriteLine($"Verified {changes.Count} written {files} against the plan.");

            return Success;
        }

        var action = string.Join(", then ", summary);
        var receipt = report.Summary(action, changes.Count, duration);
        output.WriteLine(receipt);

        return Success;
    }

    private void WriteDetails(string root, List<string> messages, List<SourceChange> changes, bool preview)
    {
        var compact = includeSummary && !preview;

        foreach (var message in messages)
        {
            if (compact && message.StartsWith("Planned "))
                continue;

            output.WriteLine(message);
        }

        var paths = changes
            .Select(change => Path.GetRelativePath(root, change.Path))
            .ToList();
        var listing = report.Paths(paths, preview, compact);

        foreach (var line in listing)
        {
            output.WriteLine(line);
        }
    }
}
