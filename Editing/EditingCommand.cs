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
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or ArgumentException
            or BadImageFormatException or System.Xml.XmlException or System.Text.Json.JsonException or InvalidOperationException)
        {
            error.WriteLine(problem.Message);
            return 1;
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

        var changes = new List<SourceChange>();
        var invalid = editingOrchestrator.Orchestrate(request, changes);
        if (invalid != null)
        {
            error.WriteLine(invalid);
            return 1;
        }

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
