using EditBear.Batch;

namespace EditBear.EditSource;

internal class EditSourceCommand
{
    private const string Usage = "Usage: edit File.cs [File.vb ...] --replace[=count]|--before|--after Find Text or --between Start End Text or --body Method Code or --properties 'Type Name' ... or --add-method Code or --add-dependency Type or --in Method --replace Find Text|--rename Old New|--extract Name [more changes] [--next File ... changes] --preview|--apply";

    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2 || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine(Usage);
            return 1;
        }

        var requests = new OrderedDictionary<string, EditSourceRequest>(StringComparer.Ordinal);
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
            var scope = string.Empty;
            while (index < modeIndex && arguments[index] != "--next")
            {
                if (arguments[index] == "--in")
                {
                    if (index + 2 >= modeIndex || string.IsNullOrWhiteSpace(arguments[index + 1]))
                    {
                        Console.Error.WriteLine(Usage);
                        return 1;
                    }

                    scope = arguments[index + 1];
                    index += 2;
                }

                var change = ParseChange(arguments, index, out var argumentsPerChange);
                if (change == null)
                {
                    return 1;
                }

                if (scope.Length == 0 && change.Operation is EditOperation.Rename or EditOperation.Extract)
                {
                    Console.Error.WriteLine("Use --in Method before --rename or --extract.");
                    return 1;
                }

                if (scope.Length > 0 && change.Operation is EditOperation.AddMethod or EditOperation.Properties
                    or EditOperation.AddDependency or EditOperation.Body)
                {
                    Console.Error.WriteLine("Place file-level changes before --in.");
                    return 1;
                }

                change.Scope = scope;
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

            // --next can refine an earlier selection. Never apply a single group twice.
            var groupPaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in files)
            {
                if (!groupPaths.Add(path))
                {
                    Console.Error.WriteLine($"'{path}' is affected by multiple steps in the same group.");
                    return 1;
                }

                if (!requests.TryGetValue(path, out var request))
                {
                    request = new EditSourceRequest { SourcePath = path };
                    requests.Add(path, request);
                }

                request.Changes.AddRange(changes);
            }

            if (index == modeIndex)
            {
                break;
            }

            index++;
        }

        var preview = arguments[^1] == "--preview";
        var result = new BatchOrchestrator().Orchestrate(requests.Values.ToList(), preview);
        return BatchCommand.Report(result, Directory.GetCurrentDirectory(), preview);
    }

    private static SourceChange? ParseChange(IReadOnlyList<string> arguments, int index, out int length)
    {
        var option = arguments[index] == "--inject" ? "--add-dependency" : arguments[index];
        var remaining = arguments.Count - 1 - index;
        length = option switch
        {
            "--between" => 4,
            "--add-method" or "--add-dependency" or "--property" or "--properties" or "--extract" => 2,
            _ => 3,
        };
        if (remaining < length)
        {
            Console.Error.WriteLine(Usage);
            return null;
        }

        if (option is "--properties" or "--property")
        {
            if (arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                Console.Error.WriteLine(Usage);
                return null;
            }

            while (option == "--properties" && length < remaining && !arguments[index + length].StartsWith("--", StringComparison.Ordinal))
            {
                length++;
            }

            return new SourceChange
            {
                Operation = EditOperation.Properties,
                Properties = arguments.Skip(index + 1).Take(length - 1).ToList(),
            };
        }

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
            "--add-method" => EditOperation.AddMethod,
            "--add-dependency" => EditOperation.AddDependency,
            "--rename" => EditOperation.Rename,
            "--extract" => EditOperation.Extract,
            "--body" => EditOperation.Body,
            _ when option.StartsWith("--", StringComparison.Ordinal) => SourceChange.ParseOperation(option[2..]),
            _ => null,
        };
        if (!operation.HasValue)
        {
            Console.Error.WriteLine(Usage);
            return null;
        }

        return new SourceChange
        {
            Operation = operation.Value,
            Find = arguments[index + 1],
            Text = arguments[index + length - 1],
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
                    files.Add(Path.GetFullPath(path));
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
