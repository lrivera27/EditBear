using System.Collections.Concurrent;
using System.Text;

namespace EditBear.Writing;

public class SourceWriter
{
    private const int ParallelReplacementThreshold = 8;
    private const int MaxReaders = 8;
    private const int MaxVerifiers = 24;
    private readonly CheckPermissions permissions = new();
    private readonly FileContents contents;
    private readonly Dictionary<string, SourceSnapshot> originals = new(SourcePaths.Comparer);

    public SourceWriter()
    {
        contents = new FileContents(permissions);
    }

    public string Read(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var bytes = File.ReadAllBytes(fullPath);
        var text = SourceEncoding.Decode(path, bytes);

        // Keep the first read even when later operations load the same path
        var snapshot = new SourceSnapshot { Bytes = bytes, Text = text };

        lock (originals)
        {
            originals.TryAdd(fullPath, snapshot);
        }

        return text;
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
            // Keep locks and final replacements on the caller while independent file I/O overlaps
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
                    var buffer = new byte[item.ByteCount];
                    item.Stage(buffer);
                }
            }

            // A stale source invalidates the entire plan, including independent edits
            var failure = CheckOriginals(batch, readers);

            if (failure != null)
                return new Result<List<WriteOutcome>>.Failure(failure);

            return Commit(batch, independent, readers);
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

        var smallBatch = changes.Count < ParallelReplacementThreshold;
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
        var folders = new ConcurrentDictionary<string, string?>(StringComparer.Ordinal);
        var items = new StagedChange[paths.Count];
        var failure = CheckInOrder(paths.Count, readers, index =>
        {
            var path = paths[index];
            var parentError = CheckFolder(path, folders);

            if (parentError != null)
                return parentError;

            var planned = PlanReplacement(path, changes[index]);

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

    private string? CheckFolder(string path, ConcurrentDictionary<string, string?> folders)
    {
        var directory = Path.GetDirectoryName(path);

        if (directory == null)
            return permissions.CheckParents(path);

        return folders.GetOrAdd(directory, _ => permissions.CheckParents(path));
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

        return PlanReplacement(path, change);
    }

    private Result<StagedChange> PlanReplacement(string path, SourceChange change)
    {
        var file = new FileInfo(path);
        var snapshot = originals.GetValueOrDefault(path);
        var invalid = contents.CheckOriginal(file, snapshot?.Bytes);

        if (invalid != null)
            return new Result<StagedChange>.Failure(invalid);

        // A byte-for-byte match lets us reuse the decoded text from planning
        var current = snapshot?.Bytes ?? File.ReadAllBytes(path);
        var encoding = SourceEncoding.Detect(current);
        var content = current.AsSpan(encoding.Preamble.Length);
        var currentText = snapshot?.Text ?? encoding.GetString(content);

        if (currentText != change.Original)
            return new Result<StagedChange>.Failure($"Source changed since planning: '{path}'.");

        var item = new StagedChange(permissions, contents, change, encoding) { Target = file, Original = current };

        return new Result<StagedChange>.Success(item);
    }

    private Result<StagedChange> PlanNew(string path, SourceChange change)
    {
        var target = new FileInfo(path);

        if (Path.Exists(path) || target.LinkTarget != null)
            return new Result<StagedChange>.Failure($"File already exists: '{path}'.");

        var encoding = change.EncodingSource == null
            ? new UTF8Encoding(false, true)
            : OriginalEncoding(change.EncodingSource);
        var item = new StagedChange(permissions, contents, change, encoding) { Target = target };

        return new Result<StagedChange>.Success(item);
    }

    private Encoding OriginalEncoding(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var snapshot = originals.GetValueOrDefault(fullPath);
        var bytes = snapshot?.Bytes ?? File.ReadAllBytes(fullPath);

        return SourceEncoding.Detect(bytes);
    }

    private string? CheckOriginals(List<StagedChange> batch, ParallelOptions? readers)
    {
        if (readers != null)
        {
            // Recheck shared parents with a fresh cache after the whole batch has been prepared
            var folders = new ConcurrentDictionary<string, string?>(StringComparer.Ordinal);

            return CheckInOrder(batch.Count, readers, index =>
            {
                var item = batch[index];

                return CheckFolder(item.Path, folders) ?? item.CheckOriginal();
            });
        }

        foreach (var item in batch)
        {
            var failure = item.CheckOriginal();

            if (failure != null)
                return failure;
        }

        return null;
    }

    private Result<List<WriteOutcome>> Commit(
        List<StagedChange> batch,
        bool independent,
        ParallelOptions? readers)
    {
        var outcomes = readers == null
            ? WriteInOrder(batch, independent)
            : WriteIndependent(batch);
        var failed = outcomes.FirstOrDefault(item => item.Error != null);

        if (failed?.Error is string error)
            return new Result<List<WriteOutcome>>.Failure(error, outcomes);

        return new Result<List<WriteOutcome>>.Success(outcomes);
    }

    private List<WriteOutcome> WriteInOrder(List<StagedChange> batch, bool independent)
    {
        var outcomes = new List<WriteOutcome>(batch.Count);

        if (batch.Count == 0)
            return outcomes;

        var buffer = independent ? new byte[batch.Max(item => item.ByteCount)] : null;

        foreach (var item in batch)
        {
            var failure = buffer == null ? null : Stage(item, buffer);
            failure ??= Replace(item);

            var outcome = Verify(item, failure);
            outcomes.Add(outcome);

            // Dependent writes must finish verification before the next replacement
            if (!independent && outcome.Error != null)
                break;
        }

        return outcomes;
    }

    private List<WriteOutcome> WriteIndependent(List<StagedChange> batch)
    {
        var readers = Math.Min(Environment.ProcessorCount, MaxVerifiers);
        var capacity = Math.Min(batch.Count, readers);
        var checks = new Queue<Task<WriteOutcome>>(capacity);
        var outcomes = new List<WriteOutcome>(batch.Count);

        // Keep a staging buffer beside the pending checks, up to the number of files
        var bufferCount = Math.Min(batch.Count, capacity + 1);
        var available = ReserveBuffers(batch, bufferCount);
        var first = available.Dequeue();
        var stage = StartStage(batch[0], first);

        try
        {
            for (var index = 0; index < batch.Count; index++)
            {
                var failure = stage
                    .GetAwaiter()
                    .GetResult();

                // Only staging can run ahead of the next ordered replacement
                if (index + 1 < batch.Count)
                {
                    var buffer = available.Dequeue();
                    stage = StartStage(batch[index + 1], buffer);
                }

                var check = ReplaceAndVerify(batch[index], failure);
                checks.Enqueue(check);

                if (checks.Count < capacity)
                    continue;

                // The oldest file owns its bytes until the reader has finished
                var oldest = checks.Dequeue();
                var outcome = FinishVerification(oldest);
                var reusable = batch[outcomes.Count].ReleaseBuffer();
                available.Enqueue(reusable);
                outcomes.Add(outcome);
            }

            foreach (var check in checks)
            {
                var outcome = FinishVerification(check);
                outcomes.Add(outcome);
            }

            return outcomes;
        }
        finally
        {
            // Join every worker before releasing locks or cleaning up a staged file
            var pending = checks
                .Cast<Task>()
                .Append(stage);

            Task
                .WhenAll(pending)
                .GetAwaiter()
                .GetResult();
        }
    }

    private Queue<byte[]> ReserveBuffers(List<StagedChange> batch, int count)
    {
        // Readers finish out of order, but we reclaim their buffers in request order
        var sizes = new int[count];

        for (var index = 0; index < batch.Count; index++)
        {
            var slot = index % count;
            sizes[slot] = Math.Max(sizes[slot], batch[index].ByteCount);
        }

        var buffers = sizes.Select(size => new byte[size]);

        return new Queue<byte[]>(buffers);
    }

    private Task<string?> StartStage(StagedChange item, byte[] buffer) =>
        Task.Run(() => Stage(item, buffer));

    private string? Stage(StagedChange item, byte[] buffer)
    {
        try
        {
            item.Stage(buffer);

            return null;
        }
        catch (Exception error) when (IsWriteFailure(error))
        {
            return error.Message;
        }
    }

    private Task<WriteOutcome> ReplaceAndVerify(StagedChange item, string? stagingError)
    {
        var failure = stagingError ?? Replace(item);

        if (failure != null)
        {
            var rejected = new WriteOutcome { Path = item.Path, Replaced = item.Replaced, Error = failure };

            return Task.FromResult(rejected);
        }

        // Compare on the reader so completed tasks retain only the outcome
        return Task.Run(() => Verify(item, null));
    }

    private string? Replace(StagedChange item)
    {
        try
        {
            return item.Replace();
        }
        catch (Exception error) when (IsWriteFailure(error))
        {
            return error.Message;
        }
    }

    private WriteOutcome Verify(StagedChange item, string? failure)
    {
        try
        {
            failure ??= item.Verify();
        }
        catch (Exception error) when (IsWriteFailure(error))
        {
            failure = error.Message;
        }

        return new WriteOutcome { Path = item.Path, Replaced = item.Replaced, Error = failure };
    }

    private WriteOutcome FinishVerification(Task<WriteOutcome> check)
    {
        return check
            .GetAwaiter()
            .GetResult();
    }

    private bool IsWriteFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;
}
