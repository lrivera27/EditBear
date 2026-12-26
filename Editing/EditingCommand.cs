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

        var outcomes = new List<WriteOutcome>();
        var problem = request.Apply ? writer.Apply(changes, outcomes) : null;
        if (problem != null && outcomes.Count > 0)
        {
            report.Execute(output, request, changes, false, timer.Elapsed, outcomes);
            error.WriteLine(problem);
            return 1;
        }

        if (problem != null)
        {
            error.WriteLine(problem);
            return 1;
        }

        report.Execute(output, request, changes, includeSummary, timer.Elapsed);
        return request.MissingMode ? 1 : 0;
    }
}
