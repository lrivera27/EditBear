using System.Text;

namespace EditBear.Writing;

public class SourceWriter
{
    private readonly CheckPermissions permissions = new();
    private readonly Dictionary<string, byte[]> originals = new(SourcePaths.Comparer);

    public string Read(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var bytes = File.ReadAllBytes(fullPath);
        var encoding = SourceEncoding.Detect(bytes);

        try
        {
            var content = bytes.AsSpan(encoding.Preamble.Length);
            var text = encoding.GetString(content);
            originals.TryAdd(fullPath, bytes);

            return text;
        }
        catch (DecoderFallbackException error)
        {
            throw new IOException($"Unsupported encoding in '{path}'.", error);
        }
    }

    public Result<List<WriteOutcome>> Apply(List<SourceChange> changes)
    {
        return WriteBatch(changes, independent: false);
    }

    public Result<List<WriteOutcome>> ApplyIndependent(List<SourceChange> changes)
    {
        return WriteBatch(changes, independent: true);
    }

    private Result<List<WriteOutcome>> WriteBatch(List<SourceChange> changes, bool independent)
    {
        var batch = new List<StagedChange>();
        var locks = new List<Mutex>();
        var paths = new HashSet<string>(SourcePaths.Comparer);

        try
        {
            // Hold every destination lock until verification and cleanup finish
            foreach (var change in changes)
            {
                var path = Path.GetFullPath(change.Path);

                if (!paths.Add(path))
                    return new Result<List<WriteOutcome>>.Failure($"Duplicate target '{path}'.");

                var handle = Acquire(path);

                if (handle == null)
                    return new Result<List<WriteOutcome>>.Failure($"Another edit is using '{path}'.");

                locks.Add(handle);
                var planned = Plan(path, change);

                if (planned is not Result<StagedChange>.Success { Value: var item })
                    return planned.PropagateFailure<List<WriteOutcome>>();

                batch.Add(item);
            }

            // Keep reused source files stable across staging and replacement
            var required = changes
                .SelectMany(change => change.RequiredFiles.Keys)
                .Select(path => Path.GetFullPath(path))
                .Distinct(SourcePaths.Comparer);

            foreach (var path in required)
            {
                if (paths.Contains(path))
                    return new Result<List<WriteOutcome>>.Failure($"A required file is also a write target: '{path}'.");

                var handle = Acquire(path);

                if (handle == null)
                    return new Result<List<WriteOutcome>>.Failure($"Another edit is using '{path}'.");

                locks.Add(handle);
            }

            // No replacement starts until every staged file has passed preflight
            foreach (var item in batch)
            {
                item.Stage();
            }

            foreach (var item in batch)
            {
                var failure = item.CheckOriginal();

                if (failure != null)
                    return new Result<List<WriteOutcome>>.Failure(failure);
            }

            return Commit(batch, independent);
        }
        catch (Exception error) when (IsWriteFailure(error))
        {
            return new Result<List<WriteOutcome>>.Failure(error.Message);
        }
        finally
        {
            originals.Clear();

            foreach (var item in batch)
            {
                item.Dispose();
            }

            foreach (var handle in locks)
            {
                handle.ReleaseMutex();
                handle.Dispose();
            }
        }
    }

    private Mutex? Acquire(string path)
    {
        var key = path.ToUpperInvariant();
        var bytes = Encoding.UTF8.GetBytes(key);
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        var name = "EditBear-" + Convert.ToHexString(hash);
        var handle = new Mutex(false, name);

        try
        {
            if (handle.WaitOne(0))
                return handle;
        }
        catch (AbandonedMutexException)
        {
            // WaitOne now owns the abandoned lock. Revalidate before committing
            return handle;
        }

        handle.Dispose();

        return null;
    }

    private Result<StagedChange> Plan(string path, SourceChange change)
    {
        var parentError = permissions.CheckParents(path);

        if (parentError != null)
            return new Result<StagedChange>.Failure(parentError);

        if (change.Original == null)
            return PlanNew(path, change);

        var file = new FileInfo(path);
        var invalid = permissions.Validate(file);

        if (invalid != null)
            return new Result<StagedChange>.Failure(invalid);

        var current = File.ReadAllBytes(path);
        var encoding = SourceEncoding.Detect(current);
        var content = current.AsSpan(encoding.Preamble.Length);
        var currentText = encoding.GetString(content);
        var changedBytes = originals.TryGetValue(path, out var original) && !current
            .AsSpan()
            .SequenceEqual(original);

        if (currentText != change.Original || changedBytes)
            return new Result<StagedChange>.Failure($"Source changed since planning: '{path}'.");

        var text = encoding.GetBytes(change.Text);
        var item = new StagedChange(permissions, change.RequiredFiles) { Path = path, Original = current, Planned = [.. encoding.Preamble, .. text] };

        return new Result<StagedChange>.Success(item);
    }

    private Result<StagedChange> PlanNew(string path, SourceChange change)
    {
        if (Path.Exists(path) || new FileInfo(path).LinkTarget != null)
            return new Result<StagedChange>.Failure($"File already exists: '{path}'.");

        var encoding = change.EncodingSource == null
            ? new UTF8Encoding(false, true)
            : OriginalEncoding(change.EncodingSource);
        var content = encoding.GetBytes(change.Text);
        var item = new StagedChange(permissions, change.RequiredFiles) { Path = path, Planned = [.. encoding.Preamble, .. content] };

        return new Result<StagedChange>.Success(item);
    }

    private Encoding OriginalEncoding(string path)
    {
        var fullPath = Path.GetFullPath(path);

        if (!originals.TryGetValue(fullPath, out var snapshot))
            snapshot = File.ReadAllBytes(fullPath);

        return SourceEncoding.Detect(snapshot);
    }

    private Result<List<WriteOutcome>> Commit(List<StagedChange> batch, bool independent)
    {
        var outcomes = new List<WriteOutcome>();
        string? firstError = null;

        foreach (var item in batch)
        {
            var outcome = Write(item);
            outcomes.Add(outcome);
            firstError ??= outcome.Error;

            // Stop dependent work while retaining every attempted write in order
            if (!independent && outcome.Error != null)
                break;
        }

        if (firstError != null)
            return new Result<List<WriteOutcome>>.Failure(firstError, outcomes);

        return new Result<List<WriteOutcome>>.Success(outcomes);
    }

    private WriteOutcome Write(StagedChange item)
    {
        string? failure;

        try
        {
            failure = item.Commit();
        }
        catch (Exception error) when (IsWriteFailure(error))
        {
            failure = error.Message;
        }

        return new WriteOutcome { Path = item.Path, Replaced = item.Replaced, Error = failure };
    }

    private bool IsWriteFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;
}
