using EditBear.FileEdits;

namespace EditBear.InspectSource;

internal class InspectMethodCommand(InspectSourceUseCase inspect)
{
    private const string Usage = "Usage: inspect File.cs [Method] [--comments|--around Text] or inspect File.cs [Files ...] --in Method [--comments|--around Text] [--next ...]";

    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2)
        {
            Console.Error.WriteLine(Usage);
            return 1;
        }

        var folder = arguments.Count == 2 && Directory.Exists(arguments[1]);
        if (folder)
        {
            var files = ListFolder(arguments[1]);
            if (files == null)
            {
                return 1;
            }

            arguments = ["inspect", .. files];
        }

        return InspectGroups(arguments, folder);
    }

    private static List<string>? ListFolder(string directory)
    {
        const int maxFiles = 12;
        try
        {
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            var files = Directory.EnumerateFiles(directory, "*", options)
                .Where(SourceFiles.IsSource)
                .Take(maxFiles + 1)
                .Order(StringComparer.Ordinal)
                .ToList();
            if (files.Count is 0 or > maxFiles)
            {
                Console.Error.WriteLine($"Choose a folder with 1 to {maxFiles} top-level .cs or .vb files, or use find Name Directory.");
                return null;
            }

            return files;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not list source files. {error.Message}");
            return null;
        }
    }

    private int InspectGroups(IReadOnlyList<string> arguments, bool folder)
    {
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

            while (index < arguments.Count && arguments[index] is not ("--around" or "--comments") && !StartsGroup(arguments[index]))
            {
                selectors.Add(arguments[index++]);
            }

            if (shared && (selectors is not [string method] || method.StartsWith("--", StringComparison.Ordinal)))
            {
                Console.Error.WriteLine(Usage);
                return 1;
            }

            var comments = index < arguments.Count && arguments[index] == "--comments";
            if (comments)
            {
                index++;
                if (selectors is not ([] or [not null]) || index < arguments.Count && !StartsGroup(arguments[index]))
                {
                    Console.Error.WriteLine("Use inspect File.cs [Method] --comments.");
                    return 1;
                }
            }

            string? around = null;
            if (index < arguments.Count && arguments[index] == "--around")
            {
                index++;
                var extraValue = index + 1 < arguments.Count && !StartsGroup(arguments[index + 1]);
                if (selectors is not ([] or [not null]) || index == arguments.Count || extraValue)
                {
                    Console.Error.WriteLine("Use inspect File.cs [Method] --around Text.");
                    return 1;
                }

                around = arguments[index++];
            }

            if (index < arguments.Count && arguments[index] == "--next")
            {
                index++;
                if (index == arguments.Count || !SourceFiles.IsSource(arguments[index]))
                {
                    Console.Error.WriteLine(Usage);
                    return 1;
                }
            }

            var showPath = folder || lastPath > 1 || index < arguments.Count;
            for (var file = firstPath; file <= lastPath; file++)
            {
                var path = arguments[file];
                // Without --in, only the last path owns the following method selectors
                var result = shared || file == lastPath || comments && selectors.Count == 0
                    ? inspect.Execute(path, selectors, around, comments)
                    : inspect.Execute(path, []);
                Report(path, result, showPath);
                if (result.Error.Length > 0)
                {
                    return 1;
                }
            }
        }

        return 0;
    }

    private static void Report(string path, SourceEditContent result, bool showPath)
    {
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
        }
    }

    private static bool StartsGroup(string argument)
    {
        return argument == "--next" || SourceFiles.IsSource(argument);
    }
}
