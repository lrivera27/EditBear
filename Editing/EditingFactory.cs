using EditBear.Writing;

namespace EditBear.Editing;

public class EditingFactory
{
    public EditingCommand Create(TextWriter output, TextWriter error, List<string> references, bool includeSummary)
    {
        var writer = new SourceWriter();
        var parse = new ParseEditingUseCase();
        var plan = new PlanEditingUseCase(writer, references);
        var format = new CheckFormattingUseCase();
        var resolve = new ResolveEditProjectsUseCase(references);
        var check = new CheckEditProjectsUseCase(references);
        var checkEditingOrchestrator = new CheckEditingOrchestrator(format, resolve, check);
        var apply = new ApplyEditingUseCase(writer);
        var report = new ChangeReport();
        var summary = new EditSummary();

        return new EditingCommand(
            output,
            error,
            includeSummary,
            parse,
            plan,
            checkEditingOrchestrator,
            apply,
            report,
            summary);
    }
}
