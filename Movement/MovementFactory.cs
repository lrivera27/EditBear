using EditBear.Writing;

namespace EditBear.Movement;

public class MovementFactory
{
    public MovementCommand Create(
        bool summary,
        List<string> references,
        TextWriter output,
        TextWriter error)
    {
        var writer = new SourceWriter();
        var files = new MovementFiles(writer);
        var compiler = new MovementCompiler(files, references);
        var methods = new MoveMethodUseCase(files, compiler);
        var types = new MoveTypeUseCase(files, compiler);
        var manage = new ManageFilesUseCase(files);
        var report = new ChangeReport();
        return new MovementCommand(summary, output, error, report, files, methods, types, manage);
    }
}
