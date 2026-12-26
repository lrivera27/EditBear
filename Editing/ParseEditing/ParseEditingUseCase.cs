namespace EditBear.Editing;

public class ParseEditingUseCase
{
    public EditingRequest Execute(List<string> arguments, string? root = null)
    {
        var request = new EditingRequest
        {
            Apply = arguments.LastOrDefault() == "--apply",
            MissingMode = arguments.LastOrDefault() is not ("--apply" or "--preview")
        };
        var values = arguments.Skip(1).SkipLast(request.MissingMode ? 0 : 1).ToList();
        request.Check = Take(values, "--check");
        request.ProjectReferences = Take(values, "--project-references");
        request.Format = Take(values, "--check-format");
        request.Details = Take(values, "--details");
        request.Compact = Take(values, "--compact");
        if (request.Compact && (request.Apply || request.MissingMode))
        {
            request.Error = "--compact requires --preview.";
            return request;
        }

        do
        {
            var group = new EditingGroup();
            request.Groups.Add(group);
            try
            {
                request.Error = Paths(group, values, root);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                request.Error = exception.Message;
            }

            if (request.Error != null)
            {
                return request;
            }

            request.Error = Operations(request, group, values);
            if (request.Error != null)
            {
                return request;
            }
        }
        while (Take(values, "--next"));

        return request;
    }

    private bool Take(List<string> values, string option)
    {
        if (values.FirstOrDefault() != option)
        {
            return false;
        }

        values.RemoveAt(0);
        return true;
    }

    private bool IsValue(string value) => !value.StartsWith("--", StringComparison.Ordinal);

    private string? Paths(EditingGroup group, List<string> values, string? root)
    {
        var each = Take(values, "--each");
        var names = values.TakeWhile(IsValue).ToList();
        values.RemoveRange(0, names.Count);
        if (names.Count <= (each ? 1 : 0))
        {
            return "Usage: supply a path after --next or edit.";
        }

        if (each && (names.Any(p => p.IndexOfAny(['?', '*']) >= 0)
            || Path.IsPathRooted(names[0]) || names[0].Split('/', '\\').Contains("..")))
        {
            return "Expected a relative source path and explicit folders after --each.";
        }

        var paths = each ? names.Skip(1).Select(p => Path.Combine(p, names[0])) : names;
        foreach (var path in paths)
        {
            var dir = Path.GetDirectoryName(path);
            var folder = string.IsNullOrEmpty(dir) ? "." : dir;
            var name = Path.GetFileName(path);
            if (name.IndexOfAny(['?', '*']) < 0)
            {
                group.Paths.Add(path);
                continue;
            }

            folder = root == null ? folder : Path.GetFullPath(folder, root);
            var matches = Directory.GetFiles(folder, name).Order(StringComparer.Ordinal).ToList();
            if (matches.Count == 0)
            {
                return $"No files matched {path}.";
            }

            group.Paths.AddRange(matches.Select(p => folder == "." ? Path.GetFileName(p) : p));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in group.Paths)
        {
            if (!seen.Add(Path.GetFullPath(path)))
            {
                return $"{path} affected by multiple steps in one group.";
            }

            if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase))
            {
                return $"Expected .cs or .vb file: {path}.";
            }
        }

        return null;
    }

    private string? Operations(EditingRequest request, EditingGroup group, List<string> values)
    {
        string? scope = null;
        var methodCounts = new List<int>();
        var pending = false;
        while (values.Count != 0 && values[0] != "--next")
        {
            var parts = values[0].Split('=', 2);
            var option = parts[0];
            values.RemoveAt(0);
            var operation = new EditOperation { Option = option, Selector = scope, MethodCounts = methodCounts };
            var countError = Counts(parts.ToList(), group.Paths.Count, operation);
            if (countError != null)
            {
                return countError;
            }

            var size = option switch
            {
                "--between" => 3,
                "--in" or "--extract" or "--add-method" or "--property" or "--inject" or "--add-dependency" => 1,
                "--body" or "--replace" or "--replace-total" or "--replace-comment" or "--before" or "--after" or "--rename" or "--extract-lines" => 2,
                "--properties" => values.TakeWhile(IsValue).Count(),
                _ => 0
            };
            if (size == 0)
            {
                return $"Usage: pass each value for change {group.Operations.Count} in group {request.Groups.Count} as one argument.";
            }

            if (values.Count < size)
            {
                return "Usage: --replace Old New or --between Left Right Text.";
            }

            operation.Values = values.GetRange(0, size);
            values.RemoveRange(0, size);
            if (option is "--in" or "--body" && (pending || string.IsNullOrWhiteSpace(operation.Values[0])))
            {
                return "Expected a nonblank method name. Try inspect with just the file path.";
            }

            if (option == "--in")
            {
                scope = operation.Values[0];
                methodCounts = operation.Counts;
                pending = true;
                continue;
            }

            pending = false;
            var invalid = Validate(operation, request.Apply);
            if (invalid != null)
            {
                return invalid;
            }

            if (option == "--body")
            {
                operation.Selector = operation.Values[0];
            }

            var hasPosition = option is "--inject" or "--add-dependency" && Take(values, "--position");
            if (hasPosition && values.Count == 0)
            {
                return "Supply a positive integer after --position.";
            }

            if (hasPosition)
            {
                operation.Values.Add(values[0]);
                values.RemoveAt(0);
                request.Check = true;
            }

            group.Operations.Add(operation);
        }

        return group.Operations.Count == 0 || pending ? "Usage: edit File --replace Old New --apply" : null;
    }

    private string? Counts(List<string> parts, int files, EditOperation operation)
    {
        if (parts.Count == 1)
        {
            return null;
        }

        if (operation.Option is not ("--in" or "--replace" or "--replace-comment" or "--replace-total"))
        {
            return "Unsupported count.";
        }

        foreach (var raw in parts[1].Split(','))
        {
            if (!int.TryParse(raw, out var count) || count < 1 || raw.Any(c => !char.IsAsciiDigit(c)))
            {
                return operation.Option == "--in" ? "Expected a positive method count." : "Expected a positive count.";
            }

            operation.Counts.Add(count);
        }

        if (operation.Option == "--replace-total" && operation.Counts.Count != 1)
        {
            return "Expected a single positive total.";
        }

        return operation.Counts.Count == 1 || operation.Counts.Count == files ? null : "Expected a count for each resolved file.";
    }

    private string? Validate(EditOperation op, bool apply)
    {
        if (op.Selector == null && op.Option is "--rename" or "--extract" or "--extract-lines")
        {
            return "Use --in before a local operation.";
        }

        if (op.Selector != null && op.Option is not ("--replace" or "--replace-comment" or "--before" or "--after" or "--between" or "--rename" or "--extract" or "--extract-lines"))
        {
            return "Unsupported operation after --in.";
        }

        if (!op.Pattern && op.MethodCounts.Count != 0)
        {
            return "Use --in=N only with a method pattern.";
        }

        if (op.Pattern && (op.Option is "--extract" or "--extract-lines" || apply && op.Option != "--replace" && op.MethodCounts.Count == 0))
        {
            return "Use --in=N for a supported method pattern after --preview.";
        }

        if (op.Option == "--replace-total" && apply && op.Counts.Count == 0)
        {
            return "Use --preview before --replace-total=N.";
        }

        return null;
    }
}
