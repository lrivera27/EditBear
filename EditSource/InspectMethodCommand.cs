using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class InspectMethodCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2)
        {
            Console.Error.WriteLine("Usage: inspect File.cs [Method] [Other.vb [Method] ...]");
            return 1;
        }

        var inspect = new InspectSourceUseCase();
        var index = 1;
        while (index < arguments.Count)
        {
            var first = index == 1;
            var path = arguments[index++];
            var hasMethod = index < arguments.Count && !SourceFiles.IsSource(arguments[index]);
            var method = hasMethod ? arguments[index++] : null;
            var result = inspect.Execute(path, method);
            if (result.Error.Length > 0)
            {
                Console.Error.WriteLine($"{path}: {result.Error}");
                return 1;
            }

            if (!first || index < arguments.Count)
            {
                Console.WriteLine(path);
            }

            Console.WriteLine(result.RemainingSource);
        }

        return 0;
    }
}
