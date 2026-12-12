using EditBear.Batch;

namespace EditBear.EditSource;

internal class EditSourceCommand
{
    private const string Usage = "Usage: edit File.cs [File.vb ...] --replace[=count]|--before|--after Find Text or --between Start End Text or --body MethodName Code [more changes] [--next File ... changes] --preview|--apply";

    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2 || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine(Usage);
            return 1;
        }

        var requests = new List<EditSourceRequest>();
        var modeIndex = arguments.Count - 1;
        var index = 1;
        while (true)
        {
            var paths = new List<string>();
            while (index < modeIndex && !arguments[index].StartsWith("--", StringComparison.Ordinal))
            {
                paths.Add(arguments[index++]);
            }

            // A separator is special only in option position. Any literal can be "--next"
            var changes = new List<SourceChange>();
            while (index < modeIndex && arguments[index] != "--next")
            {
                var argumentsPerChange = arguments[index] == "--between" ? 4 : 3;
                if (modeIndex - index < argumentsPerChange)
                {
                    Console.Error.WriteLine(Usage);
                    return 1;
                }

                var change = ParseChange(arguments, index);
                if (change == null)
                {
                    return 1;
                }

                changes.Add(change);
                index += argumentsPerChange;
            }

            if (paths.Count == 0 || changes.Count == 0)
            {
                Console.Error.WriteLine(Usage);
                return 1;
            }

            if (!TryResolvePaths(paths, out var files, out var error))
            {
                Console.Error.WriteLine(error);
                return 1;
            }

            requests.AddRange(files.Select(path => new EditSourceRequest { SourcePath = path, Changes = changes }));
            if (index == modeIndex)
            {
                break;
            }

            index++;
        }

        var preview = arguments[^1] == "--preview";
        var result = new BatchOrchestrator().Orchestrate(requests, preview);
        return BatchCommand.Report(result, Directory.GetCurrentDirectory(), preview);
    }

    private static SourceChange? ParseChange(IReadOnlyList<string> arguments, int index)
    {
        var option = arguments[index];
        if (option == "--between")
        {
            return new SourceChange
            {
                Operation = EditOperation.Between,
                Find = arguments[index + 1],
                End = arguments[index + 2],
                Text = arguments[index + 3],
            };
        }

        const string countedReplace = "--replace=";
        var expectedMatches = 1;
        if (option.StartsWith(countedReplace, StringComparison.Ordinal))
        {
            if (!SourceChange.TryParseCount(option[countedReplace.Length..], out expectedMatches))
            {
                Console.Error.WriteLine("Use a positive count such as --replace=2 for exactly two matches per file.");
                return null;
            }

            option = "--replace";
        }

        var operation = option switch
        {
            "--body" => EditOperation.Body,
            _ when option.StartsWith("--", StringComparison.Ordinal) => SourceChange.ParseOperation(option[2..]),
            _ => null,
        };
        if (!operation.HasValue)
        {
            Console.Error.WriteLine("Choose --replace, --between, --body, --before or --after for each change.");
            return null;
        }

        return new SourceChange
        {
            Operation = operation.Value,
            Find = arguments[index + 1],
            Text = arguments[index + 2],
            ExpectedMatches = expectedMatches,
        };
    }

    private static bool TryResolvePaths(List<string> paths, out List<string> files, out string error)
    {
        files = [];
        error = string.Empty;
        var options = new EnumerationOptions { IgnoreInaccessible = false };
        try
        {
            foreach (var path in paths)
            {
                var pattern = Path.GetFileName(path);
                if (!pattern.Contains('*') && !pattern.Contains('?'))
                {
                    files.Add(path);
                    continue;
                }

                // Only expand the filename. Never search subdirectories implicitly
                var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
                var matches = Directory.EnumerateFiles(directory, pattern, options).Order(StringComparer.Ordinal).ToList();
                if (matches.Count == 0)
                {
                    error = $"No files matched '{path}'.";
                    return false;
                }

                files.AddRange(matches);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = $"Could not resolve edit paths. {exception.Message}";
            return false;
        }
    }
}
