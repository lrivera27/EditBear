using EditBear.Writing;

namespace EditBear.Editing;

public class PlanEditingUseCase(SourceWriter writer, List<string>? references = null)
{
    public Result<List<SourceChange>> Execute(EditingRequest request, List<SourceChange> changes)
    {
        try
        {
            var error = Plan(request, changes);

            return error == null ? new Result<List<SourceChange>>.Success(changes) : new Result<List<SourceChange>>.Failure(error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return new Result<List<SourceChange>>.Failure(exception.Message);
        }
    }

    private string? Plan(EditingRequest request, List<SourceChange> changes)
    {
        var bindings = new LocalBindings(changes, references ?? []);
        var byPath = changes.ToDictionary(c => Path.GetFullPath(c.Path), StringComparer.OrdinalIgnoreCase);
        foreach (var group in request.Groups)
        {
            for (var index = 0; index < group.Paths.Count; index++)
            {
                var path = group.Paths[index];
                var key = Path.GetFullPath(path);
                if (!byPath.TryGetValue(key, out var change))
                {
                    var original = writer.Read(path);
                    change = new SourceChange { Path = path, Original = original, Text = original };
                    changes.Add(change);
                    byPath.Add(key, change);
                }

                var error = PlanFile(request, group, change, index, bindings);
                if (error != null)
                {
                    var groupNumber = request.Groups.IndexOf(group) + 1;
                    var prefix = request.Groups.Count > 1 ? $"Group {groupNumber}. " : "";
                    var fullPath = Path.GetFullPath(path);
                    return $"'{fullPath}': {prefix}{error}";
                }
            }

            var totals = CheckTotals(group, request);
            if (totals != null)
            {
                return totals;
            }
        }

        return null;
    }

    private string? CheckTotals(EditingGroup group, EditingRequest request)
    {
        foreach (var operation in group.Operations.Where(o => o.Option == "--replace-total"))
        {
            var number = group.Operations.IndexOf(operation) + 1;
            var count = operation.Counts.FirstOrDefault();
            if (count > 0 && count != operation.Total)
            {
                return $"Change {number} expected {count} but found {operation.Total}.";
            }

            if (operation.Total == 0)
            {
                return $"Change {number} found no exact match.";
            }

            request.Messages.Add($"Change {number} --replace-total={operation.Total}");
        }

        return null;
    }

    private string? PlanFile(
        EditingRequest request,
        EditingGroup group,
        SourceChange change,
        int index,
        LocalBindings bindings)
    {
        var original = change.Text;
        var source = new EditSource(change.Path, original);
        foreach (var op in group.Operations)
        {
            var step = request.Steps.GetValueOrDefault(change.Path) + 1;
            request.Steps[change.Path] = step;
            var error = PlanOperation(request, source, op, index, bindings);
            if (error != null)
            {
                return $"Change {step} {error}";
            }

            var text = source.Source.WithChanges(source.Changes).ToString();
            var updated = new EditSource(change.Path, text);
            var failure = new EditValidation().Validate(source, updated, op);
            if (failure != null)
            {
                return $"Change {step} {failure}";
            }

            if (request.Details && op.Option == "--replace-total")
            {
                request.Messages.Add($"{change.Path} Change {step} matched {source.Changes.Count}");
            }

            source = updated;
        }

        change.Text = source.Text;
        if (change.Text == original)
        {
            return "No change to this file.";
        }

        if (source.Basic)
        {
            return null;
        }

        var semantic = group.Operations.Any(o => o.Option is "--rename" or "--extract-lines");
        var code = group.Operations.Any(o => o.Option != "--replace-comment");
        if (request.Check || request.ProjectReferences || semantic || code && ProjectScope.Find(change.Path) != null)
        {
            request.CheckedPaths.Add(change.Path);
            return source.SyntaxError == null ? null : $"Invalid C# edit. {source.SyntaxError}";
        }

        return null;
    }

    private string? PlanOperation(
        EditingRequest request,
        EditSource source,
        EditOperation op,
        int index,
        LocalBindings bindings)
    {
        var comments = op.Option == "--replace-comment";
        var scoped = op.Selector != null;
        var restricted = op.Option is "--rename" or "--extract" or "--extract-lines";
        var directivesUnsupported = source.Basic || source.Conditional || restricted && op.Option != "--rename";
        if (!comments && scoped && source.Directives.Count != 0 && directivesUnsupported)
        {
            return "Cannot safely edit with preprocessor directives.";
        }

        if (scoped && !comments && source.SyntaxError != null)
        {
            return $"syntax error: {source.SyntaxError}";
        }

        if (op.Pattern && op.Option == "--body")
        {
            return "Could not find exact method for --body.";
        }

        var selection = new MethodSelection(source, op, index);
        if (selection.Error != null)
        {
            return selection.Error;
        }

        var methods = selection.Targets;
        var locals = new LocalEdit(source, bindings);
        if (op.Pattern)
        {
            var list = methods.Select(m => $"{m.Name}:{m.Line}");
            var detail = request.Details ? " " + string.Join(" ", list) : "";
            var plural = methods.Count == 1 ? "" : "s";
            request.Messages.Add($"{source.Path} matched {methods.Count} method{plural} for '{op.Selector}'.{detail}");
        }

        var literal = new LiteralEdit(source, op, index);
        if (methods.Count == 0)
        {
            return FileOperation(request, source, op, literal);
        }

        foreach (var method in methods)
        {
            var error = op.Option switch
            {
                "--body" => new BodyEdit(source).Plan(method, op.Values[1]),
                "--rename" or "--extract" or "--extract-lines" => locals.Plan(method, op),
                _ => literal.Plan(method)
            };
            if (error != null)
            {
                var prefix = restricted ? $"{op.Option} in '{op.Selector}' " : "";
                return $"{prefix}{error} {method.Name}:{method.Line}";
            }
        }

        var count = restricted ? methods.Count : source.Changes.Count;
        Count(request, op, count);
        return null;
    }

    private string? FileOperation(
        EditingRequest request,
        EditSource source,
        EditOperation op,
        LiteralEdit literal)
    {
        var member = op.Option is "--add-method" or "--add-dependency" or "--inject" or "--properties" or "--property";
        var error = member ? new MemberEdit(source).Plan(op) : literal.Plan(null);
        if (error != null)
        {
            return error;
        }

        var count = op.Option switch
        {
            "--properties" => op.Values.Count,
            _ when member => 1,
            _ => source.Changes.Count
        };
        Count(request, op, count);
        return null;
    }

    private void Count(EditingRequest request, EditOperation operation, int count)
    {
        operation.Total += count;
        var noun = operation.Option switch
        {
            "--replace-comment" => "comment replacement",
            "--before" or "--after" => "insertion",
            "--between" => "section",
            "--body" => "method body",
            "--rename" => "local",
            "--properties" or "--property" => "property",
            "--add-method" => "method",
            "--inject" or "--add-dependency" => "dependency",
            "--extract-lines" or "--extract" => $"extracted {operation.Values[^1]} from {operation.Selector}",
            "--replace" or "--replace-total" => "replacement",
            _ => "change"
        };
        request.Counts[noun] = request.Counts.GetValueOrDefault(noun) + count;
    }
}
