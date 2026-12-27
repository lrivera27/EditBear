using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class FileEdit(string path, LocalBindings bindings, bool check)
{
    public Result<FileEditResult> Plan(string original, List<EditOperation> operations, int index, int previous)
    {
        var source = new EditSource(path, original);
        var validation = new EditValidation();
        var independent = new IndependentReplacements(source, validation);
        var batch = independent.PlanPrefix(operations, index, previous);
        var steps = new List<EditStep>();

        if (batch != null)
        {
            source = batch.Updated;
            steps.AddRange(batch.Steps);
        }

        // Resume ordered planning at the first dependent or uncertain operation
        foreach (var operation in operations.Skip(steps.Count))
        {
            var number = previous + steps.Count + 1;
            var selection = new MethodSelection(source);
            var selected = selection.Select(operation, index);

            if (selected is not Result<List<MethodTarget>>.Success { Value: var methods })
                return Failure(number, selected.PropagateFailure<FileEditResult>().Error);

            var planned = Replacements(source, operation, methods, index);

            if (planned is not Result<List<TextChange>>.Success { Value: var changes })
                return Failure(number, planned.PropagateFailure<FileEditResult>().Error);

            var updated = source.WithChanges(changes);
            var error = validation.Validate(source, updated, operation, changes);

            if (error != null)
                return Failure(number, error);

            var step = new EditStep
            {
                Operation = operation,
                Path = path,
                Number = number,
                Count = Count(operation, methods, changes),
                Methods = operation.Pattern ? methods.ConvertAll(method => new MethodMatch { Name = method.Name, Line = method.Line }) : []
            };
            steps.Add(step);
            source = updated;
        }

        if (source.Text == original)
            return new Result<FileEditResult>.Failure("No change to this file.");

        var needsCheck = !source.Basic && RequiresCheck(operations);

        if (needsCheck && source.SyntaxError != null)
            return new Result<FileEditResult>.Failure($"Invalid C# edit. {source.SyntaxError}");

        var result = new FileEditResult { Text = source.Text, Steps = steps, Check = needsCheck };

        return new Result<FileEditResult>.Success(result);
    }

    private Result<FileEditResult>.Failure Failure(int number, string error)
    {
        return new Result<FileEditResult>.Failure($"Change {number} {error}");
    }

    private Result<List<TextChange>> Replacements(
        EditSource source,
        EditOperation operation,
        List<MethodTarget> methods,
        int index)
    {
        if (operation.Member)
        {
            var member = new MemberEdit(source);

            return member.Plan(operation);
        }

        var literal = new LiteralEdit(source, operation, index);

        if (methods.Count == 0)
            return literal.Plan(null);

        var changes = new List<TextChange>();
        var locals = new LocalEdit(source, bindings);
        var body = new BodyEdit(source);

        foreach (var method in methods)
        {
            var planned = operation.Option switch
            {
                "--body" => body.Plan(method, operation.Values[1]),
                _ when operation.Local => locals.Plan(method, operation),
                _ => literal.Plan(method)
            };

            if (planned is not Result<List<TextChange>>.Success { Value: var replacements })
            {
                var failure = planned.PropagateFailure<List<TextChange>>();
                var prefix = operation.Local ? $"{operation.Option} in '{operation.Selector}' " : "";

                return new Result<List<TextChange>>.Failure($"{prefix}{failure.Error} {method.Name}:{method.Line}");
            }

            changes.AddRange(replacements);
        }

        return new Result<List<TextChange>>.Success(changes);
    }

    private int Count(EditOperation operation, List<MethodTarget> methods, List<TextChange> changes)
    {
        return operation.Option switch
        {
            "--properties" => operation.Values.Count,
            _ when operation.Member => 1,
            _ when operation.Local => methods.Count,
            _ => changes.Count
        };
    }

    private bool RequiresCheck(List<EditOperation> operations)
    {
        if (check || operations.Any(operation => operation.Option is "--rename" or "--extract-lines"))
            return true;

        var editsCode = operations.Any(operation => operation.Option != "--replace-comment");

        return editsCode && ProjectScope.Find(path) != null;
    }
}
