using EditBear.Writing;

namespace EditBear.Editing;

public class PlanEditingUseCase(SourceWriter writer, List<string>? references = null)
    : IUseCase<PlanEditingRequest, EditingPlan>
{
    public Result<EditingPlan> Execute(PlanEditingRequest request)
    {
        // Restrict every refactoring target to the current compilation before reading or planning
        if (request.Sources != null && !InScope(request.Groups, request.Sources))
            return new Result<EditingPlan>.Failure("An edit must stay within the current source scope.");

        try
        {
            // Apply groups in order, reading standalone targets only when first needed
            return PlanGroups(request);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return new Result<EditingPlan>.Failure(exception.Message);
        }
    }

    private bool InScope(List<EditingGroup> groups, List<SourceChange> sources)
    {
        var paths = sources
            .Select(source => source.Path)
            .ToHashSet(SourcePaths.Comparer);

        return groups
            .SelectMany(group => group.Paths)
            .All(paths.Contains);
    }

    private Result<EditingPlan> PlanGroups(PlanEditingRequest request)
    {
        var changes = request.Sources?.ConvertAll(CopySource) ?? [];
        var byPath = changes.ToDictionary(file => Path.GetFullPath(file.Path), SourcePaths.Comparer);
        var plan = new EditingPlan { Changes = changes };
        var bindings = new LocalBindings(changes, references ?? [], request.Sources != null);
        var steps = new Dictionary<string, int>(SourcePaths.Comparer);

        foreach (var group in request.Groups)
        {
            var completed = new EditGroupResult();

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

                var previous = steps.GetValueOrDefault(key);
                var file = new FileEdit(change.Path, bindings, request.Check);
                var edited = file.Plan(change.Text, group.Operations, index, previous);

                if (edited is not Result<FileEditResult>.Success { Value: var result })
                {
                    var failure = edited.PropagateFailure<EditingPlan>();
                    var groupNumber = request.Groups.IndexOf(group) + 1;
                    var prefix = request.Groups.Count > 1 ? $"Group {groupNumber}. " : "";

                    return new Result<EditingPlan>.Failure($"'{key}': {prefix}{failure.Error}");
                }

                change.Text = result.Text;
                steps[key] = previous + result.Steps.Count;
                completed.Steps.AddRange(result.Steps);

                if (result.Check)
                    plan.CheckedPaths.Add(change.Path);
            }

            var totals = CheckTotals(group.Operations, completed.Steps);

            if (totals is not Result<Dictionary<int, int>>.Success { Value: var verified })
                return totals.PropagateFailure<EditingPlan>();

            completed.ReplacementTotals = verified;
            plan.Groups.Add(completed);
        }

        return new Result<EditingPlan>.Success(plan);
    }

    private SourceChange CopySource(SourceChange file)
    {
        return new SourceChange
        {
            Path = file.Path,
            Text = file.Text,
            Original = file.Original,
            EncodingSource = file.EncodingSource
        };
    }

    private Result<Dictionary<int, int>> CheckTotals(List<EditOperation> operations, List<EditStep> steps)
    {
        var totals = new Dictionary<int, int>();

        foreach (var operation in operations.Where(operation => operation.Option == "--replace-total"))
        {
            var number = operations.IndexOf(operation) + 1;
            var count = operation.Counts.FirstOrDefault();
            var actual = steps
                .Where(step => step.Operation == operation)
                .Sum(step => step.Count);

            if (count > 0 && count != actual)
                return new Result<Dictionary<int, int>>.Failure($"Change {number} expected {count} but found {actual}.");

            if (actual == 0)
                return new Result<Dictionary<int, int>>.Failure($"Change {number} found no exact match.");

            totals.Add(number, actual);
        }

        return new Result<Dictionary<int, int>>.Success(totals);
    }
}
