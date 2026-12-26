using EditBear.Writing;

namespace EditBear.Movement;

public class CommitMovementUseCase(SourceWriter writer, MovementFiles files)
{
    private readonly CheckPermissions permissions = new();

    public Result<MovementPlan> Execute(MovementPlan plan, bool preview)
    {
        try
        {
            var error = Commit(plan, preview);

            return Result<MovementPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Result<MovementPlan>.Failure(exception.Message);
        }
    }

    private string? Commit(MovementPlan plan, bool preview)
    {
        using var locks = new RemovalLocks();
        var paths = plan.Removals.Keys.ToList();
        if (plan.CopyDestination != null)
        {
            paths.Add(plan.CopyDestination);
        }

        foreach (var path in paths.Where(_ => !preview))
        {
            var busy = locks.Acquire(path);
            if (busy != null)
            {
                return busy;
            }
        }

        foreach (var change in plan.Changes.Where(change => change.Original != null))
        {
            var file = new FileInfo(change.Path);
            var failure = permissions.Validate(file);
            if (failure != null)
            {
                return failure;
            }
        }

        foreach (var removal in plan.Removals)
        {
            var failure = Verify(removal);
            if (failure != null)
            {
                return failure;
            }
        }

        if (preview)
        {
            return null;
        }

        var writeError = plan.CopyDestination == null
            ? writer.Apply(plan.Changes)
            : Copy(plan.CopyDestination, plan.Removals.Single());
        if (writeError != null)
        {
            return writeError;
        }

        foreach (var removal in plan.Removals)
        {
            var failure = Verify(removal);
            if (failure != null)
            {
                return failure;
            }

            File.Delete(removal.Key);
            if (Path.Exists(removal.Key))
            {
                return $"Removal failed for '{removal.Key}'.";
            }
        }

        return null;
    }

    private string? Copy(string destination, KeyValuePair<string, byte[]> source)
    {
        var invalid = files.Validate(destination, create: true, allowVisualBasic: true);
        if (invalid != null)
        {
            return invalid;
        }

        var folder = new FileInfo(destination).Directory ?? throw new IOException("Missing parent directory.");
        folder.Create();
        var temporary = Path.Combine(folder.FullName, $".editbear-{Guid.NewGuid():N}.tmp");
        var staged = false;
        try
        {
            using (var stream = permissions.CreateStage(temporary))
            {
                staged = true;
                stream.Write(source.Value);
            }

            permissions.Preserve(source.Key, temporary);
            var error = Verify(source);
            if (error != null)
            {
                return error;
            }

            if (!permissions.Matches(source.Key, temporary))
            {
                return $"Permissions changed since staging: '{source.Key}'.";
            }

            File.Move(temporary, destination);
            staged = false;
            var bytes = File.ReadAllBytes(destination);
            return bytes.AsSpan().SequenceEqual(source.Value) ? null : $"Verification failed for '{destination}'.";
        }
        finally
        {
            if (staged)
            {
                File.Delete(temporary);
            }
        }
    }

    private string? Verify(KeyValuePair<string, byte[]> removal)
    {
        var file = new FileInfo(removal.Key);
        var failure = permissions.Validate(file);
        if (failure != null)
        {
            return failure;
        }

        var bytes = File.ReadAllBytes(removal.Key);
        return bytes.AsSpan().SequenceEqual(removal.Value) ? null : $"Source changed: '{removal.Key}'.";
    }
}
