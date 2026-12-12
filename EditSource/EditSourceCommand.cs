using EditBear.Batch;

namespace EditBear.EditSource;

internal class EditSourceCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        var paths = arguments.Skip(1).TakeWhile(argument => !argument.StartsWith("--", StringComparison.Ordinal)).ToList();
        var firstChange = paths.Count + 1;
        var changeArguments = arguments.Count - firstChange - 1;
        const int argumentsPerChange = 3;
        if (paths.Count == 0 || changeArguments <= 0 || changeArguments % argumentsPerChange != 0
            || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine("Usage: edit File.cs [File.vb ...] --replace[=count]|--before|--after Find Text [more changes] --preview|--apply");
            return 1;
        }

        var changes = new List<SourceChange>();
        for (var index = firstChange; index < arguments.Count - 1; index += argumentsPerChange)
        {
            var option = arguments[index];
            const string countedReplace = "--replace=";
            var expectedMatches = 1;
            if (option.StartsWith(countedReplace, StringComparison.Ordinal))
            {
                if (!SourceChange.TryParseCount(option[countedReplace.Length..], out expectedMatches))
                {
                    Console.Error.WriteLine("Use a positive count such as --replace=2 for exactly two matches per file.");
                    return 1;
                }

                option = "--replace";
            }

            var operation = option.StartsWith("--", StringComparison.Ordinal) ? SourceChange.ParseOperation(option[2..]) : null;
            if (!operation.HasValue)
            {
                Console.Error.WriteLine("Choose --replace, --before or --after for each change.");
                return 1;
            }

            changes.Add(new SourceChange
            {
                Operation = operation.Value,
                Find = arguments[index + 1],
                Text = arguments[index + 2],
                ExpectedMatches = expectedMatches,
            });
        }

        if (!TryResolvePaths(paths, out var files, out var error))
        {
            Console.Error.WriteLine(error);
            return 1;
        }

        var requests = files.Select(path => new EditSourceRequest { SourcePath = path, Changes = changes }).ToList();
        var preview = arguments[^1] == "--preview";
        var result = new BatchOrchestrator().Orchestrate(requests, preview);
        return BatchCommand.Report(result, Directory.GetCurrentDirectory(), preview);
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
