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
        var prepareEditChecksOrchestrator = new PrepareEditChecksOrchestrator(format, resolve);
        var apply = new ApplyEditingUseCase(writer);
        var report = new ChangeReport();
        var summary = new EditSummary();

        return new EditingCommand(
            output,
            error,
            includeSummary,
            writer,
            parse,
            plan,
            prepareEditChecksOrchestrator,
            () => CreateProjectChecks(references),
            apply,
            report,
            summary);
    }

    private CheckEditProjectOrchestrator CreateProjectChecks(List<string> references)
    {
        var readProject = new ReadEditProjectUseCase();
        var readSnapshot = new ReadSnapshotReferencesUseCase();
        var readRestored = new ReadRestoredReferencesUseCase(references);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var check = new CheckEditProjectUseCase();

        return new CheckEditProjectOrchestrator(readProject, readSnapshot, readRestored, loadGraph, check);
    }
}
