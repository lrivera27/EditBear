using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.ManageFiles;

internal class SourceFileCommand(
    ParseSourceFileArgumentsUseCase parseArguments,
    SourceFileOrchestrator orchestrator,
    ReportSourceFileChangesUseCase report)
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        var request = parseArguments.Execute(arguments);
        if (request.Error.Length > 0)
        {
            return report.Execute(request, result: null, summary);
        }

        var result = orchestrator.Orchestrate(request.Sources, request.Destination, request.Preview);
        return report.Execute(request, result, summary);
    }

    public static SourceFileCommand Create()
    {
        var parseArguments = new ParseSourceFileArgumentsUseCase();
        var planRemoval = new PlanFileRemovalUseCase();
        var applyEdits = ApplyFileEditsUseCase.Create();
        var orchestrator = new SourceFileOrchestrator(planRemoval, applyEdits);
        var report = new ReportSourceFileChangesUseCase();
        return new SourceFileCommand(parseArguments, orchestrator, report);
    }
}
