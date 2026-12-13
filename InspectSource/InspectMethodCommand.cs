using EditBear.FileEdits;

namespace EditBear.InspectSource;

internal class InspectMethodCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        const string usage = "Usage: inspect File.cs [Method ...] or inspect File.cs [Files ...] --in Method [--around Text] [--next ...]";
        if (arguments.Count < 2)
        {
            Console.Error.WriteLine(usage);
            return 1;
        }

        var inspect = new InspectSourceUseCase();
        var index = 1;
        while (index < arguments.Count)
        {
            var firstPath = index++;
            while (index < arguments.Count && SourceFiles.IsSource(arguments[index]))
            {
                index++;
            }

            var lastPath = index - 1;
            var shared = index < arguments.Count && arguments[index] == "--in";
            if (shared)
            {
                index++;
            }

            var selectors = new List<string?>();
            if (!shared && index < arguments.Count && arguments[index] == "--outline")
            {
                selectors.Add(null);
                index++;
            }

            while (index < arguments.Count && arguments[index] != "--around" && !StartsGroup(arguments[index]))
            {
                selectors.Add(arguments[index++]);
            }

            if (shared && (selectors is not [string method] || method.StartsWith("--", StringComparison.Ordinal)))
            {
                Console.Error.WriteLine(usage);
                return 1;
            }

            string? around = null;
            if (index < arguments.Count && arguments[index] == "--around")
            {
                index++;
                var extraValue = index + 1 < arguments.Count && !StartsGroup(arguments[index + 1]);
                if (selectors is not [not null] || index == arguments.Count || extraValue)
                {
                    Console.Error.WriteLine("Use inspect File.cs Method --around Text.");
                    return 1;
                }

                around = arguments[index++];
            }

            if (index < arguments.Count && arguments[index] == "--next")
            {
                index++;
                if (index == arguments.Count || !SourceFiles.IsSource(arguments[index]))
                {
                    Console.Error.WriteLine(usage);
                    return 1;
                }
            }

            var showPath = lastPath > 1 || index < arguments.Count;
            for (var file = firstPath; file <= lastPath; file++)
            {
                var path = arguments[file];
                // Without --in, only the last path owns the following selectors
                var result = shared || file == lastPath
                    ? inspect.Execute(path, selectors, around)
                    : inspect.Execute(path);
                if (result.RemainingSource.Length > 0)
                {
                    if (showPath)
                    {
                        Console.WriteLine(path);
                    }

                    Console.WriteLine(result.RemainingSource);
                }

                if (result.Error.Length > 0)
                {
                    Console.Error.WriteLine($"{path}: {result.Error}");
                    return 1;
                }
            }
        }

        return 0;
    }

    private static bool StartsGroup(string argument)
    {
        return argument == "--next" || SourceFiles.IsSource(argument);
    }
}
