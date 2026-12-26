using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Editing;

public class EditingCommand(
    TextWriter output,
    TextWriter error,
    bool includeSummary,
    ParseEditingUseCase parse,
    EditingOrchestrator editingOrchestrator,
    SourceWriter writer,
    ReportEditingUseCase report)
{
    public int Run(List<string> arguments)
    {
        try
        {
            return Execute(arguments);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Execute(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();
        var request = parse.Execute(arguments);
        if (request.MissingMode)
        {
            error.WriteLine("No mode. Preview only. Use --apply to write.");
        }

        if (request.Error != null)
        {
            error.WriteLine(request.Error);
            return 1;
        }

        var result = editingOrchestrator.Orchestrate(request);

        if (result is Result<List<SourceChange>>.Failure failure)
        {
            error.WriteLine(failure.Error);

            return 1;
        }

        var changes = ((Result<List<SourceChange>>.Success)result).Value;

        var written = request.Apply ? writer.ApplyIndependent(changes) : null;

        if (written is Result<List<WriteOutcome>>.Failure failureResult)
            return ReportWriteFailure(request, changes, timer.Elapsed, failureResult);

        report.Execute(output, request, changes, includeSummary, timer.Elapsed);
        return request.MissingMode ? 1 : 0;
    }

    private int ReportWriteFailure(
        EditingRequest request,
        List<SourceChange> changes,
        TimeSpan elapsed,
        Result<List<WriteOutcome>>.Failure failure)
    {
        if (failure.PartialResult is { Count: > 0 } outcomes)
            report.Execute(output, request, changes, false, elapsed, outcomes);

        error.WriteLine(failure.Error);

        return 1;
    }
}
