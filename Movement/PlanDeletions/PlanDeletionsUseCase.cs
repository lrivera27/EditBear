namespace EditBear.Movement;

public class PlanDeletionsUseCase(MovementPaths paths) : IUseCase<List<string>, MovementPlan>
{
    public Result<MovementPlan> Execute(List<string> sources)
    {
        // Capture every original in order before permitting any deletion
        var removals = new List<Removal>();
        var seen = new HashSet<string>(SourcePaths.Comparer);

        foreach (var source in sources)
        {
            var captured = ReadSource(source);

            if (captured is not Result<Removal>.Success { Value: var removal })
                return captured.PropagateFailure<MovementPlan>();

            if (!seen.Add(removal.Path))
                return new Result<MovementPlan>.Failure($"Duplicate source '{source}'.");

            removals.Add(removal);
        }

        // Keep the complete batch together for rechecking under lock
        var plan = new MovementPlan { Removals = removals };

        return new Result<MovementPlan>.Success(plan);
    }

    private Result<Removal> ReadSource(string source)
    {
        try
        {
            var invalid = paths.Validate(source, allowVisualBasic: true);

            if (invalid != null)
                return new Result<Removal>.Failure(invalid);

            var full = Path.GetFullPath(source);
            var removal = new Removal { Path = full, Original = File.ReadAllBytes(full) };

            return new Result<Removal>.Success(removal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Result<Removal>.Failure(exception.Message);
        }
    }
}
