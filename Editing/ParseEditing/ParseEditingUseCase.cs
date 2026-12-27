using System.IO.Enumeration;

namespace EditBear.Editing;

public class ParseEditingUseCase : IUseCase<ParseEditingRequest, EditingRequest>
{
    public Result<EditingRequest> Execute(ParseEditingRequest input)
    {
        // Isolate the requested mode from the file and operation arguments
        var mode = input.Arguments.LastOrDefault();
        var missing = mode is not ("--apply" or "--preview" or "--diff");
        var arguments = input.Arguments
            .Skip(1)
            .SkipLast(missing ? 0 : 1);
        var values = new Queue<string>(arguments);

        // Consume the ordered switches before reading any paths
        var request = new EditingRequest
        {
            Apply = mode == "--apply",
            Diff = mode == "--diff",
            MissingMode = missing,
            Check = Take(values, "--check"),
            ProjectReferences = Take(values, "--project-references"),
            Format = Take(values, "--check-format"),
            Details = Take(values, "--details"),
            Compact = Take(values, "--compact")
        };

        if (request.Compact && mode != "--preview")
            return new Result<EditingRequest>.Failure("--compact requires --preview.", request);

        // Resolve each group in order, preserving the mode for failure reporting
        var parsed = ReadGroups(values, input, request.Apply);

        if (parsed is not Result<List<EditingGroup>>.Success { Value: var groups })
        {
            var failure = parsed.PropagateFailure<EditingRequest>();

            return new Result<EditingRequest>.Failure(failure.Error, request);
        }

        // Explicit constructor positions also require a compiler check
        request.Groups = groups;
        request.Check |= groups
            .SelectMany(group => group.Operations)
            .Any(operation => operation.Position != null);

        return new Result<EditingRequest>.Success(request);
    }

    private Result<List<EditingGroup>> ReadGroups(Queue<string> values, ParseEditingRequest input, bool apply)
    {
        var groups = new List<EditingGroup>();

        do
        {
            var paths = ReadPaths(values, input);

            if (paths is not Result<List<string>>.Success { Value: var files })
                return paths.PropagateFailure<List<EditingGroup>>();

            var operations = ReadOperations(values, files.Count, groups.Count + 1, apply);

            if (operations is not Result<List<EditOperation>>.Success { Value: var edits })
                return operations.PropagateFailure<List<EditingGroup>>();

            groups.Add(new EditingGroup { Paths = files, Operations = edits });
        }
        while (Take(values, "--next"));

        return new Result<List<EditingGroup>>.Success(groups);
    }

    private bool Take(Queue<string> values, string option)
    {
        if (!values.TryPeek(out var next) || next != option)
            return false;

        values.Dequeue();

        return true;
    }

    private Result<List<string>> ReadPaths(Queue<string> values, ParseEditingRequest input)
    {
        var each = Take(values, "--each");
        var names = new List<string>();

        while (values.TryPeek(out var name) && IsValue(name))
        {
            names.Add(name);
            values.Dequeue();
        }

        if (names.Count <= (each ? 1 : 0))
            return new Result<List<string>>.Failure("Usage: supply a path after --next or edit.");

        try
        {
            if (each && !ValidRelativePath(names))
                return new Result<List<string>>.Failure("Expected a relative source path and explicit folders after --each.");

            var paths = each ? names
                .Skip(1)
                .Select(folder => Path.Combine(folder, names[0])) : names;

            return ExpandPaths(paths, input.Root, input.PlannedPaths);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new Result<List<string>>.Failure(exception.Message);
        }
    }

    private bool IsValue(string value) => !value.StartsWith("--", StringComparison.Ordinal);

    private bool ValidRelativePath(List<string> names)
    {
        if (names.Any(path => path.IndexOfAny(['?', '*']) >= 0))
            return false;

        if (Path.IsPathRooted(names[0]))
            return false;

        return !names[0]
            .Split('/', '\\')
            .Contains("..");
    }

    private Result<List<string>> ExpandPaths(IEnumerable<string> paths, string? root, List<string> plannedPaths)
    {
        var resolved = new List<string>();

        foreach (var path in paths)
        {
            var name = Path.GetFileName(path);

            if (name.IndexOfAny(['?', '*']) < 0)
            {
                resolved.Add(path);

                continue;
            }

            var directory = Path.GetDirectoryName(path);
            var folder = string.IsNullOrEmpty(directory) ? "." : directory;
            folder = root == null ? folder : Path.GetFullPath(folder, root);
            var matches = MatchingFiles(folder, name, plannedPaths);

            if (matches.Count == 0)
                return new Result<List<string>>.Failure($"No files matched {path}.");

            var displayPaths = matches.Select(match => folder == "." ? Path.GetFileName(match) : match);
            resolved.AddRange(displayPaths);
        }

        if (root != null)
        {
            resolved = resolved
                .Select(path => Path.GetFullPath(path, root))
                .ToList();
        }

        var seen = new HashSet<string>(SourcePaths.Comparer);

        foreach (var path in resolved)
        {
            var fullPath = Path.GetFullPath(path);

            if (!seen.Add(fullPath))
                return new Result<List<string>>.Failure($"{path} affected by multiple steps in one group.");

            if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase))
                return new Result<List<string>>.Failure($"Expected .cs or .vb file: {path}.");
        }

        return new Result<List<string>>.Success(resolved);
    }

    private List<string> MatchingFiles(string folder, string pattern, List<string> plannedPaths)
    {
        var files = Directory.GetFiles(folder, pattern);

        if (plannedPaths.Count == 0)
        {
            return files
                .Order(StringComparer.Ordinal)
                .ToList();
        }

        // Match new in-memory files using the same wildcard rules as Directory.GetFiles
        var directory = Path.TrimEndingDirectorySeparator(folder);
        var expression = FileSystemName.TranslateWin32Expression(pattern);
        var ignoreCase = OperatingSystem.IsWindows();
        var additional = plannedPaths.Where(path =>
        {
            var parent = Path.GetDirectoryName(path);

            if (!string.Equals(directory, parent, SourcePaths.Comparison))
                return false;

            var name = Path.GetFileName(path);

            return FileSystemName.MatchesWin32Expression(expression, name, ignoreCase);
        });

        return files
            .Union(additional, SourcePaths.Comparer)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private Result<List<EditOperation>> ReadOperations(
        Queue<string> values,
        int files,
        int group,
        bool apply)
    {
        var operations = new List<EditOperation>();
        string? scope = null;
        IReadOnlyList<int> methodCounts = Array.Empty<int>();
        var pending = false;

        while (values.TryPeek(out var token) && token != "--next")
        {
            var parts = values
                .Dequeue()
                .Split('=', 2);
            var option = parts[0];
            var countText = parts.ElementAtOrDefault(1);
            var parsed = Counts(option, countText, files);

            if (parsed is not Result<IReadOnlyList<int>>.Success { Value: var counts })
                return parsed.PropagateFailure<List<EditOperation>>();

            var arguments = ReadOperands(values, option, operations.Count, group);

            if (arguments is not Result<List<string>>.Success { Value: var operands })
                return arguments.PropagateFailure<List<EditOperation>>();

            if (option is "--in" or "--body" && (pending || string.IsNullOrWhiteSpace(operands[0])))
                return new Result<List<EditOperation>>.Failure("Expected a nonblank method name. Try inspect with just the file path.");

            if (option == "--in")
            {
                scope = operands[0];
                methodCounts = counts;
                pending = true;

                continue;
            }

            pending = false;
            var operation = new EditOperation
            {
                Option = option,
                Values = operands,
                Selector = scope,
                Counts = counts,
                MethodCounts = methodCounts
            };
            var invalid = Validate(operation, apply);

            if (invalid != null)
                return new Result<List<EditOperation>>.Failure(invalid);

            if (option == "--body")
                operation.Selector = operands[0];

            var hasPosition = option is "--inject" or "--add-dependency" && Take(values, "--position");

            if (hasPosition && values.Count == 0)
                return new Result<List<EditOperation>>.Failure("Supply a positive integer after --position.");

            if (hasPosition)
                operation.Position = values.Dequeue();

            operations.Add(operation);
        }

        if (pending)
            return new Result<List<EditOperation>>.Failure("Usage: edit File.cs --in Method --replace Old New --preview");

        if (operations.Count == 0)
            return new Result<List<EditOperation>>.Failure("Usage: edit File --replace Old New --apply");

        return new Result<List<EditOperation>>.Success(operations);
    }

    private Result<List<string>> ReadOperands(Queue<string> values, string option, int change, int group)
    {
        var size = option switch
        {
            "--between" => 3,
            "--in" or "--extract" or "--add-method" or "--property" or "--inject" or "--add-dependency" => 1,
            "--body" or "--replace" or "--replace-total" or "--replace-comment" or "--before" or "--after" or "--rename" or "--extract-lines" => 2,
            "--properties" => values
                .TakeWhile(IsValue)
                .Count(),
            _ => 0
        };

        if (size == 0 && option == "--properties")
            return new Result<List<string>>.Failure("Usage: --properties 'int Rank' 'string Name'");

        if (size == 0)
            return new Result<List<string>>.Failure($"Usage: pass each value for change {change} in group {group} as one argument.");

        if (values.Count < size)
        {
            var example = OperandExample(option);

            return new Result<List<string>>.Failure($"Usage: {example}");
        }

        var operands = new List<string>(size);

        for (var i = 0; i < size; i++)
        {
            var operand = values.Dequeue();
            operands.Add(operand);
        }

        return new Result<List<string>>.Success(operands);
    }

    private string OperandExample(string option)
    {
        return option switch
        {
            "--in" => "--in Method --replace Old New",
            "--rename" => "--in Method --rename oldName newName",
            "--between" => "--between Left Right Text",
            "--before" or "--after" => $"{option} Anchor Text",
            "--body" => "--body Method Text",
            "--extract-lines" => "--in Method --extract-lines 4-8 Helper",
            "--extract" => "--in Method --extract Helper",
            "--add-method" => "--add-method 'public int Read() => 1;'",
            "--property" => "--property 'int Rank'",
            "--inject" or "--add-dependency" => $"{option} IStore",
            _ => $"{option} Old New"
        };
    }

    private Result<IReadOnlyList<int>> Counts(string option, string? text, int files)
    {
        if (text == null)
            return new Result<IReadOnlyList<int>>.Success([]);

        if (option is not ("--in" or "--replace" or "--replace-comment" or "--replace-total"))
            return new Result<IReadOnlyList<int>>.Failure("Unsupported count.");

        var counts = new List<int>();

        foreach (var raw in text.Split(','))
        {
            if (!int.TryParse(raw, out var count) || count < 1 || raw.Any(c => !char.IsAsciiDigit(c)))
            {
                var message = option == "--in" ? "Expected a positive method count." : "Expected a positive count.";

                return new Result<IReadOnlyList<int>>.Failure(message);
            }

            counts.Add(count);
        }

        if (option == "--replace-total" && counts.Count != 1)
            return new Result<IReadOnlyList<int>>.Failure("Expected a single positive total.");

        if (counts.Count != 1 && counts.Count != files)
            return new Result<IReadOnlyList<int>>.Failure("Expected a count for each resolved file.");

        return new Result<IReadOnlyList<int>>.Success(counts);
    }

    private string? Validate(EditOperation operation, bool apply)
    {
        var option = operation.Option;

        if (operation.Selector == null && option == "--rename")
            return "Use --in Method --rename oldName newName for a local. For a C# member try rename Color.Red Crimson --preview.";

        if (operation.Selector == null && operation.Local)
            return "Use --in before a local operation.";

        if (operation.Selector != null && option is not ("--replace" or "--replace-total" or "--replace-comment" or "--before" or "--after" or "--between" or "--rename" or "--extract" or "--extract-lines"))
            return "Unsupported operation after --in.";

        if (!operation.Pattern && operation.MethodCounts.Count != 0)
            return "Use --in=N only with a method pattern.";

        var unconfirmed = apply && option != "--replace" && operation.MethodCounts.Count == 0;

        if (operation.Pattern && (operation.Extraction || unconfirmed))
            return "Use --in=N for a supported method pattern after --preview.";

        if (option == "--replace-total" && apply && operation.Counts.Count == 0)
            return "Use --preview before --replace-total=N.";

        return null;
    }
}
