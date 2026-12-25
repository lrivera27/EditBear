namespace EditBear.Discovery;

public class FindOrchestrator(ReadSourceFileUseCase readSourceFile, FindClassUseCase findClass)
{
    public FindResult Orchestrate(string name, string path)
    {
        var source = readSourceFile.Execute(path);
        if (source.Error != null)
        {
            return new FindResult { Error = source.Error };
        }

        var lines = findClass.Execute(source.Text, name);
        return new FindResult { Lines = lines };
    }
}
