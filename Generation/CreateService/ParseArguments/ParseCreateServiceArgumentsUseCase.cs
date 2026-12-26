namespace EditBear.Generation;

public class ParseCreateServiceArgumentsUseCase(GenerationRules rules) : IUseCase<List<string>, ParseCreateServiceArgumentsResult>
{
    public Result<ParseCreateServiceArgumentsResult> Execute(List<string> args)
    {
        // Check the service path, namespace and example registration syntax
        if (!HasServiceArguments(args))
            return new Result<ParseCreateServiceArgumentsResult>.Failure("Usage: create-service Service.cs Namespace --like Program.cs Example --inject Dependencies");

        var name = Path.GetFileNameWithoutExtension(args[0]);

        // Keep generated sources inside the project and outside build folders
        if (!IsProjectDestination(args[0], name))
            return new Result<ParseCreateServiceArgumentsResult>.Failure("Choose a new class name within the project.");

        // Defer option errors until the project and example have been checked
        var selection = ReadSelection(args, name);
        var request = new ParseCreateServiceArgumentsResult
        {
            CompositionPath = args[3],
            Selection = selection,
            Destination = new ServiceDestination { Path = args[0], Name = name, Namespace = args[1] }
        };

        return new Result<ParseCreateServiceArgumentsResult>.Success(request);
    }

    private bool HasServiceArguments(List<string> args)
    {
        if (args is not [_, _, "--like", _, _, _, _, ..])
            return false;

        if (!args[0].EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            return false;

        if (!rules.NamespaceName(args[1]))
            return false;

        return rules.NamespaceName(args[4]);
    }

    private bool IsProjectDestination(string path, string name)
    {
        var destination = Path.GetRelativePath(Environment.CurrentDirectory, path);

        if (!rules.ClassName(name))
            return false;

        if (Path.IsPathRooted(destination))
            return false;

        if (destination.StartsWith('.'))
            return false;

        return !destination
            .Split(Path.DirectorySeparatorChar)
            .Any(segment => segment is "bin" or "obj");
    }

    private ServiceSelection ReadSelection(List<string> args, string name)
    {
        var selection = new ServiceSelection { ServiceName = name, Example = args[4] };

        if (args[5] == "--inject")
            selection.Dependencies = args[6..];

        if (args is [_, _, _, _, _, "--interface", var contract, "--into", var consumer])
        {
            selection.Contract = contract;
            selection.Consumer = consumer;
        }

        return selection;
    }
}
