using EditBear.Batch;

namespace EditBear.EditSource;

internal class EditSourceCommand
{
    private const string Usage = "Usage: edit File.cs [File.vb ...] --replace[=count[,count...]]|--before|--after Find Text or --between Start End Text or --body Method Code or --properties 'Type Name' ... or --add-method Code or --add-dependency Type or --in Method --replace Find Text|--rename Old New|--extract Name [more changes] [--next File ... changes] --preview|--apply";

    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2 || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine(Usage);
            return 1;
        }

        var groups = new List<EditSourceGroup>();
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

            groups.Add(new EditSourceGroup { Paths = paths, Changes = changes });

            if (index == modeIndex)
            {
                break;
            }

            index++;
        }

        var preview = arguments[^1] == "--preview";
        var result = new EditSourceOrchestrator().Orchestrate(groups, preview);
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
        var counts = new List<int>();
        if (option.StartsWith(countedReplace, StringComparison.Ordinal))
        {
            foreach (var value in option[countedReplace.Length..].Split(','))
            {
                if (!SourceChange.TryParseCount(value, out var count))
                {
                    Console.Error.WriteLine("Use a positive count per file, e.g. --replace=2 or --replace=1,2.");
                    return null;
                }

                counts.Add(count);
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
            ExpectedMatches = counts.Count == 1 ? counts[0] : 1,
            FileCounts = counts.Count > 1 ? counts : [],
        };
    }
}
