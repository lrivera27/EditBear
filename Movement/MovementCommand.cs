using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Movement;

public class MovementCommand(
    bool summary,
    TextWriter output,
    TextWriter error,
    ChangeReport report,
    ParseMovementArgumentsUseCase parse,
    MoveFileOrchestrator moveFileOrchestrator,
    PlanDeletionsUseCase planDeletions,
    MoveMethodOrchestrator moveMethodOrchestrator,
    MoveTypeOrchestrator moveTypeOrchestrator,
    CommitMovementUseCase commit)
{
    private const int Success = 0;
    private const int Failure = 1;

    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            // Resolve the verb and mode for both planning and reporting
            var parsed = parse.Execute(arguments);

            if (parsed is not Result<MovementRequest>.Success { Value: var request })
                return ReportFailure(parsed);

            // Finish all planning before acquiring locks
            var planned = Plan(request);

            if (planned is not Result<MovementPlan>.Success { Value: var plan })
                return ReportFailure(planned);

            var completion = new CommitMovementRequest { Plan = plan, Preview = request.Preview };

            // Recheck all sources and commit only an explicit apply
            var completed = commit.Execute(completion);

            if (completed is Result<CommitMovementResult>.Failure failure)
                return ReportCommitFailure(failure);

            return Report(request, plan, timer.Elapsed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private Result<MovementPlan> Plan(MovementRequest request)
    {
        if (request.Verb is "move-method" or "move-tests")
        {
            var selection = new MoveMethodArguments
            {
                Arguments = request.Arguments,
                Tests = request.Verb == "move-tests"
            };

            // Move one method or an ordered selection of tests
            return moveMethodOrchestrator.Orchestrate(selection);
        }

        return request.Verb switch
        {
            // Rewrite and recompile the projects affected by the move
            "move-type" => moveTypeOrchestrator.Orchestrate(request.Arguments),
            // Preserve the original file bytes
            "move-file" => moveFileOrchestrator.Orchestrate(request.Arguments),
            // Validate the whole deletion batch in input order
            "delete-files" => planDeletions.Execute(request.Arguments),
            _ => throw new UnreachableException()
        };
    }

    private int Report(MovementRequest request, MovementPlan plan, TimeSpan elapsed)
    {
        var removed = plan.Removals.Select(removal => removal.Path);
        var paths = plan.Changes
            .Select(change => change.Path)
            .Concat(removed)
            .Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path))
            .ToList();

        if (plan.CopyDestination != null)
            paths.Insert(0, plan.CopyDestination);

        var lines = FormatPaths(request, paths);

        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        if (request.Preview)
            return Success;

        var message = CompletionMessage(request.Verb, plan, paths.Count, elapsed);
        output.WriteLine(message);

        return Success;
    }

    private IEnumerable<string> FormatPaths(MovementRequest request, List<string> paths)
    {
        if (request.Verb != "delete-files")
            return report.Paths(paths, request.Preview, compact: false);

        var label = request.Preview ? "Would delete" : "Deleted";

        return paths.Select(path => $"{label} {path}");
    }

    private string CompletionMessage(string verb, MovementPlan plan, int count, TimeSpan elapsed)
    {
        var unit = count == 1 ? "file" : "files";

        if (!summary)
        {
            var written = plan.Removals.Count == 0 ? "written " : "";

            return verb == "delete-files" ? $"Verified removal of {count} {unit}." : $"Verified {count} {written}{unit}.";
        }

        var methods = plan.MethodNames;
        var suffix = methods.Count == 1 ? "" : "s";
        var action = verb switch
        {
            "move-method" => $"moved method {methods.Single()}",
            "move-tests" => $"moved {methods.Count} test method{suffix}",
            "move-type" => "moved 1 class",
            "move-file" => "moved 1 file",
            "delete-files" => $"deleted {count} {unit}",
            _ => throw new UnreachableException()
        };

        return report.Summary(action, count, elapsed);
    }

    private int ReportCommitFailure(Result<CommitMovementResult>.Failure failure)
    {
        if (failure.PartialResult is not { } completed)
            return ReportFailure(failure);

        var directory = Environment.CurrentDirectory;
        var writes = report.WriteDetails(directory, completed.Writes);

        foreach (var line in writes)
        {
            output.WriteLine(line);
        }

        foreach (var path in completed.Removed)
        {
            var relative = Path.GetRelativePath(directory, path);
            output.WriteLine($"Deleted {relative}");
        }

        return ReportFailure(failure);
    }

    private int ReportFailure<T>(Result<T> outcome) where T : notnull
    {
        if (outcome is not Result<T>.Failure failure)
            throw new UnreachableException();

        error.WriteLine(failure.Error);

        return Failure;
    }
}
