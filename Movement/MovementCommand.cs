using EditBear.Writing;
using System.Diagnostics;

namespace EditBear.Movement;

public class MovementCommand(
    bool summary,
    TextWriter output,
    TextWriter error,
    ChangeReport report,
    MovementOrchestrator movementOrchestrator)
{
    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();
        if (arguments.Count < 3 || arguments[^1] is not ("--apply" or "--preview"))
        {
            return Fail("End with --preview or --apply.");
        }

        var preview = arguments[^1] == "--preview";
        var request = arguments[..^1];

        try
        {
            var result = movementOrchestrator.Orchestrate(request, preview);

            if (result is not Result<MovementPlan>.Success { Value: var plan })
            {
                return Fail(((Result<MovementPlan>.Failure)result).Error);
            }

            Report(plan, preview, timer.Elapsed);
            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Fail(string message)
    {
        error.WriteLine(message);
        return 1;
    }

    private void Report(MovementPlan plan, bool preview, TimeSpan elapsed)
    {
        var paths = plan.Changes.Select(change => change.Path).Concat(plan.Removals.Keys)
            .Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path)).ToList();
        if (plan.CopyDestination != null)
        {
            paths.Insert(0, plan.CopyDestination);
        }

        var deletion = plan.Changes.Count == 0 && plan.CopyDestination == null;
        var label = preview ? "Would delete" : "Deleted";
        var lines = deletion ? paths.Select(path => label + " " + path) : report.Paths(paths, preview, false);
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        if (preview)
        {
            return;
        }

        var unit = paths.Count == 1 ? "file" : "files";
        var written = plan.Removals.Count == 0 ? "written " : "";
        var verification = deletion ? $"Verified removal of {paths.Count} {unit}." : $"Verified {paths.Count} {written}{unit}.";
        var result = summary ? report.Summary(plan.Action, paths.Count, elapsed) : verification;
        output.WriteLine(result);
    }
}
