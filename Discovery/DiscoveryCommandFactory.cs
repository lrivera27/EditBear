namespace EditBear.Discovery;

public class DiscoveryCommandFactory
{
    public DiscoveryCommand Create(TextReader? input, TextWriter output, TextWriter error)
    {
        var readSourceFile = new ReadSourceFileUseCase();
        var findClass = new FindClassUseCase();
        var findOrchestrator = new FindOrchestrator(readSourceFile, findClass);

        var discoverFiles = new DiscoverFilesUseCase();
        var parseFocusQuery = new ParseFocusQueryUseCase();
        var decoder = new SourceDecoder();
        var focusSource = new FocusSource();
        var focus = new FocusUseCase(decoder, focusSource);
        var focusOrchestrator = new FocusOrchestrator(parseFocusQuery, discoverFiles, focus);

        var inspectProjects = new InspectProjectsUseCase();
        var projectMapOrchestrator = new ProjectMapOrchestrator(discoverFiles, inspectProjects);

        return new DiscoveryCommand(
            findOrchestrator,
            focusOrchestrator,
            projectMapOrchestrator,
            input,
            output,
            error);
    }
}
