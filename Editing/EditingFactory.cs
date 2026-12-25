using EditBear.Writing;

namespace EditBear.Editing;

public class EditingFactory
{
    public EditingCommand Create(TextWriter output, TextWriter error, List<string> references, bool includeSummary)
    {
        var writer = new SourceWriter();
        var parse = new ParseEditingUseCase();
        var plan = new PlanEditingUseCase(writer, references);
        var check = new CheckEditingUseCase(references);
        var editingOrchestrator = new EditingOrchestrator(plan, check);
        var report = new ReportEditingUseCase();
        return new EditingCommand(output, error, includeSummary, parse, editingOrchestrator, writer, report);
    }
}
