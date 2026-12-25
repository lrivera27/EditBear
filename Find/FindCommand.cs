namespace EditBear.Find;

public class FindCommand(
    ReadSourceFileUseCase readSourceFile,
    FindClassUseCase findClass,
    TextWriter output,
    TextWriter error)
{
    private const int Success = 0;
    private const int Failure = 1;

    public int Run(List<string> arguments)
    {
        if (arguments is not [_, var name, var path] || string.IsNullOrWhiteSpace(name))
        {
            return ReportError("Usage: EditBear find <name> <file.cs>");
        }

        var source = readSourceFile.Execute(path);
        if (source.Error != null)
        {
            return ReportError(source.Error);
        }

        var lines = findClass.Execute(source.Text, name);
        ReportMatches(path, name, lines);
        return Success;
    }

    private int ReportError(string message)
    {
        error.WriteLine(message);
        return Failure;
    }

    private void ReportMatches(string path, string name, List<int> lines)
    {
        foreach (var line in lines)
        {
            output.WriteLine($"{path}:{line} class {name}");
        }

        output.WriteLine($"{name} declarations: {lines.Count}");
    }
}
