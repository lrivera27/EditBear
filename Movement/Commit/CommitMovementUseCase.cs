using EditBear.Writing;

namespace EditBear.Movement;

public class CommitMovementUseCase(SourceWriter writer, MovementPaths paths) : IUseCase<CommitMovementRequest, CommitMovementResult>
{
    private readonly CheckPermissions permissions = new();

    public Result<CommitMovementResult> Execute(CommitMovementRequest request)
    {
        var plan = request.Plan;
        var completed = new CommitMovementResult();

        // Retain each verified change even if the next file is locked
        try
        {
            // Hold removal and copy locks across validation, writes and deletion
            using var locks = new FileLocks();
            var targets = CommitPaths(plan);
            var busy = request.Preview ? null : locks.Acquire(targets);

            if (busy != null)
                return new Result<CommitMovementResult>.Failure(busy);

            // Previews perform the same preflight without acquiring locks
            var invalid = CheckSources(plan);

            if (invalid != null)
                return new Result<CommitMovementResult>.Failure(invalid);

            if (request.Preview)
                return new Result<CommitMovementResult>.Success(completed);

            // Verify all writes before allowing the first removal
            var written = Write(plan);

            if (written is not Result<List<WriteOutcome>>.Success { Value: var verified })
                return WriteFailure(written);

            completed.Writes = verified;

            // Recheck each original and record only confirmed removals
            foreach (var removal in plan.Removals)
            {
                var failure = Remove(removal);

                if (failure != null)
                    return Failure(failure, completed);

                completed.Removed.Add(removal.Path);
            }

            return new Result<CommitMovementResult>.Success(completed);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Failure(exception.Message, completed);
        }
    }

    private IEnumerable<string> CommitPaths(MovementPlan plan)
    {
        var sources = plan.Removals.Select(removal => removal.Path);

        return plan.CopyDestination == null ? sources : sources.Append(plan.CopyDestination);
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

    private Result<List<WriteOutcome>> Write(MovementPlan plan)
    {
        if (plan.CopyDestination == null)
            return writer.Apply(plan.Changes);

        var source = plan.Removals.Single();

        return Copy(plan.CopyDestination, source);
    }

    private Result<List<WriteOutcome>> Copy(string destination, Removal source)
    {
        var invalid = paths.Validate(destination, create: true, allowVisualBasic: true);

        if (invalid != null)
            return new Result<List<WriteOutcome>>.Failure(invalid);

        var folder = new FileInfo(destination).Directory;

        if (folder == null)
            return new Result<List<WriteOutcome>>.Failure("Missing parent directory.");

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
                return new Result<List<WriteOutcome>>.Failure(error);

            if (!permissions.Matches(source.Path, temporary))
                return new Result<List<WriteOutcome>>.Failure($"Permissions changed since staging: '{source.Path}'.");

            File.Move(temporary, destination);
            staged = false;
            var failure = VerifyCopy(destination, source);
            var outcome = new WriteOutcome { Path = destination, Replaced = true, Error = failure };

            if (failure != null)
                return new Result<List<WriteOutcome>>.Failure(failure, [outcome]);

            return new Result<List<WriteOutcome>>.Success([outcome]);
        }
        finally
        {
            if (staged)
                File.Delete(temporary);
        }
    }

    private string? VerifyCopy(string destination, Removal source)
    {
        try
        {
            var bytes = File.ReadAllBytes(destination);

            return bytes
                .AsSpan()
                .SequenceEqual(source.Original) ? null : $"Verification failed for '{destination}'.";
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return exception.Message;
        }
    }

    private string? Remove(Removal removal)
    {
        var failure = Verify(removal);

        if (failure != null)
            return failure;

        File.Delete(removal.Path);

        return Path.Exists(removal.Path) ? $"Removal failed for '{removal.Path}'." : null;
    }

    private Result<CommitMovementResult>.Failure WriteFailure(Result<List<WriteOutcome>> written)
    {
        var failure = written.PropagateFailure<List<WriteOutcome>>();

        if (failure.PartialResult == null)
            return failure.Propagate<CommitMovementResult>();

        var completed = new CommitMovementResult { Writes = failure.PartialResult };

        return new Result<CommitMovementResult>.Failure(failure.Error, completed);
    }

    private Result<CommitMovementResult>.Failure Failure(string error, CommitMovementResult completed)
    {
        if (completed.Writes.Count == 0 && completed.Removed.Count == 0)
            return new Result<CommitMovementResult>.Failure(error);

        return new Result<CommitMovementResult>.Failure(error, completed);
    }

    private bool IsFileError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
