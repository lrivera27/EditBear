using System.Text;

namespace EditBear.Writing;

public class SourceWriter
{
    private const int ParallelReadThreshold = 64;
    private const int MaxReaders = 8;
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

            // Parallel readers share only the original byte snapshots
            lock (originals)
            {
                originals.TryAdd(fullPath, bytes);
            }

            return text;
        }
        catch (DecoderFallbackException error)
        {
            throw new IOException($"Unsupported encoding in '{path}'.", error);
        }
    }

    internal void DiscardReadSnapshots()
    {
        originals.Clear();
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
        List<StagedChange>? batch = null;
        using var locks = new FileLocks();

        try
        {
            // Keep locks and writes on the calling thread. Only read independent replacements concurrently
            var readers = ReadersFor(changes, independent);
            var prepared = PrepareTargets(changes, locks, readers);

            if (prepared is not Result<List<StagedChange>>.Success { Value: var targets })
                return prepared.PropagateFailure<List<WriteOutcome>>();

            batch = targets;

            // Keep reused source files stable across staging and replacement
            var required = changes
                .SelectMany(change => change.RequiredFiles.Keys)
                .Select(path => Path.GetFullPath(path))
                .Distinct(SourcePaths.Comparer);

            foreach (var path in required)
            {
                var busy = locks.AcquireRequired(path);

                if (busy != null)
                    return new Result<List<WriteOutcome>>.Failure(busy);
            }

            // Dependent writes require every destination to be staged before the first change
            if (!independent)
            {
                foreach (var item in batch)
                {
                    item.Stage();
                }
            }

            // A stale source invalidates the entire plan, including independent edits
            var failure = CheckOriginals(batch, readers);

            if (failure != null)
                return new Result<List<WriteOutcome>>.Failure(failure);

            return Commit(batch, independent);
        }
        catch (Exception error) when (IsWriteFailure(error))
        {
            return new Result<List<WriteOutcome>>.Failure(error.Message);
        }
        finally
        {
            DiscardReadSnapshots();

            batch?.ForEach(item => item.Dispose());
        }
    }

    private ParallelOptions? ReadersFor(List<SourceChange> changes, bool independent)
    {
        if (!independent)
            return null;

        var smallBatch = changes.Count < ParallelReadThreshold;
        var singleWorker = Environment.ProcessorCount == 1;

        if (smallBatch || singleWorker)
            return null;

        if (changes.Any(change => change.Original == null))
            return null;

        if (changes.Any(change => change.RequiredFiles.Count != 0))
            return null;

        var readers = Math.Min(Environment.ProcessorCount, MaxReaders);

        return new ParallelOptions { MaxDegreeOfParallelism = readers };
    }

    private Result<List<StagedChange>> PrepareTargets(
        List<SourceChange> changes,
        FileLocks locks,
        ParallelOptions? readers)
    {
        if (readers != null)
            return PrepareReplacements(changes, locks, readers);

        var batch = new List<StagedChange>(changes.Count);

        foreach (var change in changes)
        {
            var path = Path.GetFullPath(change.Path);
            var busy = locks.Acquire(path);

            if (busy != null)
                return new Result<List<StagedChange>>.Failure(busy);

            var planned = Plan(path, change);

            if (planned is not Result<StagedChange>.Success { Value: var item })
                return planned.PropagateFailure<List<StagedChange>>();

            batch.Add(item);
        }

        return new Result<List<StagedChange>>.Success(batch);
    }

    private Result<List<StagedChange>> PrepareReplacements(
        List<SourceChange> changes,
        FileLocks locks,
        ParallelOptions readers)
    {
        var paths = new List<string>(changes.Count);
        string? blocked = null;

        try
        {
            foreach (var change in changes)
            {
                var path = Path.GetFullPath(change.Path);
                blocked = locks.Acquire(path);

                if (blocked != null)
                    break;

                paths.Add(path);
            }
        }
        catch (Exception error) when (IsWriteFailure(error))
        {
            blocked = error.Message;
        }

        // A bad source in the locked prefix takes precedence over a later lock conflict
        var items = new StagedChange[paths.Count];
        var failure = CheckInOrder(paths.Count, readers, index =>
        {
            var planned = Plan(paths[index], changes[index]);

            if (planned is not Result<StagedChange>.Success { Value: var item })
                return planned.PropagateFailure<List<StagedChange>>().Error;

            items[index] = item;

            return null;
        });

        if (failure != null)
            return new Result<List<StagedChange>>.Failure(failure);

        if (blocked != null)
            return new Result<List<StagedChange>>.Failure(blocked);

        var batch = items.ToList();

        return new Result<List<StagedChange>>.Success(batch);
    }

    private string? CheckInOrder(int count, ParallelOptions readers, Func<int, string?> check)
    {
        var failures = new string?[count];

        Parallel.For(0, count, readers, (index, loop) =>
        {
            try
            {
                failures[index] = check(index);
            }
            catch (Exception error) when (IsWriteFailure(error))
            {
                failures[index] = error.Message;
            }

            // Break still completes every earlier index even when a later check finishes first
            if (failures[index] != null)
                loop.Break();
        });

        return failures.FirstOrDefault(failure => failure != null);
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

    private string? CheckOriginals(List<StagedChange> batch, ParallelOptions? readers)
    {
        if (readers != null)
            return CheckInOrder(batch.Count, readers, index => batch[index].CheckOriginal());

        foreach (var item in batch)
        {
            var failure = item.CheckOriginal();

            if (failure != null)
                return failure;
        }

        return null;
    }

    private Result<List<WriteOutcome>> Commit(List<StagedChange> batch, bool independent)
    {
        var outcomes = new List<WriteOutcome>();
        string? firstError = null;

        foreach (var item in batch)
        {
            var outcome = Write(item, independent);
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

    private WriteOutcome Write(StagedChange item, bool independent)
    {
        string? failure;

        try
        {
            // A staging error belongs to this file when its neighbors can complete independently
            if (independent)
                item.Stage();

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
