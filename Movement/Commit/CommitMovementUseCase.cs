using EditBear.Writing;

namespace EditBear.Movement;

public class CommitMovementUseCase(SourceWriter writer, MovementPaths paths) : IUseCase<CommitMovementRequest, MovementPlan>
{
    private readonly CheckPermissions permissions = new();

    public Result<MovementPlan> Execute(CommitMovementRequest request)
    {
        var plan = request.Plan;

        try
        {
            // Hold removal and copy locks across validation, writes and deletion
            using var locks = new RemovalLocks();
            var busy = request.Preview ? null : locks.Acquire(plan);

            if (busy != null)
                return new Result<MovementPlan>.Failure(busy);

            // Previews perform the same preflight without acquiring locks
            var invalid = CheckSources(plan);

            if (invalid != null)
                return new Result<MovementPlan>.Failure(invalid);

            if (request.Preview)
                return new Result<MovementPlan>.Success(plan);

            // Verify all writes before allowing the first removal
            var writeError = Write(plan);

            if (writeError != null)
                return new Result<MovementPlan>.Failure(writeError);

            // Recheck each original immediately before deleting it
            var removalError = Remove(plan.Removals);

            return Result<MovementPlan>.FromValidation(plan, removalError);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Result<MovementPlan>.Failure(exception.Message);
        }
    }

    private string? CheckSources(MovementPlan plan)
    {
        foreach (var change in plan.Changes.Where(change => change.Original != null))
        {
            var file = new FileInfo(change.Path);
            var failure = permissions.Validate(file);

            if (failure != null)
                return failure;
        }

        foreach (var removal in plan.Removals)
        {
            var failure = Verify(removal);

            if (failure != null)
                return failure;
        }

        return null;
    }

    private string? Verify(Removal removal)
    {
        var file = new FileInfo(removal.Path);
        var failure = permissions.Validate(file);

        if (failure != null)
            return failure;

        var bytes = File.ReadAllBytes(removal.Path);

        return bytes
            .AsSpan()
            .SequenceEqual(removal.Original) ? null : $"Source changed: '{removal.Path}'.";
    }

    private string? Write(MovementPlan plan)
    {
        if (plan.CopyDestination == null)
            return writer.Apply(plan.Changes);

        var source = plan.Removals.Single();

        return Copy(plan.CopyDestination, source);
    }

    private string? Copy(string destination, Removal source)
    {
        var invalid = paths.Validate(destination, create: true, allowVisualBasic: true);

        if (invalid != null)
            return invalid;

        var folder = new FileInfo(destination).Directory;

        if (folder == null)
            return "Missing parent directory.";

        folder.Create();
        var temporary = Path.Combine(folder.FullName, $".editbear-{Guid.NewGuid():N}.tmp");
        var staged = false;

        try
        {
            using (var stream = permissions.CreateStage(temporary))
            {
                staged = true;
                stream.Write(source.Original);
            }

            permissions.Preserve(source.Path, temporary);
            var error = Verify(source);

            if (error != null)
                return error;

            if (!permissions.Matches(source.Path, temporary))
                return $"Permissions changed since staging: '{source.Path}'.";

            File.Move(temporary, destination);
            staged = false;
            var bytes = File.ReadAllBytes(destination);

            return bytes
                .AsSpan()
                .SequenceEqual(source.Original) ? null : $"Verification failed for '{destination}'.";
        }
        finally
        {
            if (staged)
                File.Delete(temporary);
        }
    }

    private string? Remove(List<Removal> removals)
    {
        foreach (var removal in removals)
        {
            var failure = Verify(removal);

            if (failure != null)
                return failure;

            File.Delete(removal.Path);

            if (Path.Exists(removal.Path))
                return $"Removal failed for '{removal.Path}'.";
        }

        return null;
    }
}
