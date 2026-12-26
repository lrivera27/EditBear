using System.Text;

namespace EditBear.Writing;

public class SourceWriter
{
    private readonly CheckPermissions permissions = new();
    private readonly Dictionary<string, byte[]> originals = new(StringComparer.Ordinal);

    public string Read(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var bytes = File.ReadAllBytes(fullPath);
        var encoding = EncodingOf(bytes);
        try
        {
            var text = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
            originals.TryAdd(fullPath, bytes);
            return text;
        }
        catch (DecoderFallbackException error)
        {
            throw new IOException($"Unsupported encoding in '{path}'.", error);
        }
    }

    public string? Apply(List<SourceChange> changes)
    {
        return Apply(changes, null);
    }

    public string? Apply(List<SourceChange> changes, List<WriteOutcome>? outcomes)
    {
        var batch = new List<StagedChange>();
        var locks = new List<Mutex>();
        try
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var change in changes)
            {
                var path = Path.GetFullPath(change.Path);
                if (!paths.Add(path))
                {
                    return $"Duplicate target '{path}'.";
                }

                var busy = Acquire(path, locks);
                if (busy != null)
                {
                    return busy;
                }

                var failure = Plan(path, change, batch);
                if (failure != null)
                {
                    return failure;
                }
            }

            foreach (var item in batch)
            {
                Stage(item);
            }

            foreach (var item in batch)
            {
                var failure = CheckOriginal(item);
                if (failure != null)
                {
                    return failure;
                }
            }

            // Only independent edits may continue after a late file failure
            if (outcomes != null)
            {
                return CommitIndependent(batch, outcomes);
            }

            foreach (var item in batch)
            {
                var failure = Commit(item);
                if (failure != null)
                {
                    return failure;
                }
            }

            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return error.Message;
        }
        finally
        {
            originals.Clear();
            foreach (var item in batch)
            {
                CleanUp(item.TemporaryPath);
            }

            foreach (var handle in locks)
            {
                handle.ReleaseMutex();
                handle.Dispose();
            }
        }
    }

    private string? CommitIndependent(List<StagedChange> batch, List<WriteOutcome> outcomes)
    {
        string? firstError = null;
        foreach (var item in batch)
        {
            var outcome = new WriteOutcome { Path = item.Path };
            try
            {
                outcome.Error = Commit(item);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                outcome.Error = error.Message;
            }

            outcome.Replaced = item.TemporaryPath == null;
            outcomes.Add(outcome);
            firstError ??= outcome.Error;
        }

        return firstError;
    }

    private string? Acquire(string path, List<Mutex> locks)
    {
        var key = path.ToUpperInvariant();
        var bytes = Encoding.UTF8.GetBytes(key);
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        var name = "EditBear-" + Convert.ToHexString(hash);
        var handle = new Mutex(false, name);
        try
        {
            if (!handle.WaitOne(0))
            {
                handle.Dispose();
                return $"Another edit is using '{path}'.";
            }
        }
        catch (AbandonedMutexException)
        {
            // WaitOne now owns the abandoned lock. Revalidate before committing
        }

        locks.Add(handle);
        return null;
    }

    private string? Plan(string path, SourceChange change, List<StagedChange> batch)
    {
        var parentError = permissions.CheckParents(path);
        if (parentError != null)
        {
            return parentError;
        }

        if (change.Original == null)
        {
            return PlanNew(path, change, batch);
        }

        var file = new FileInfo(path);
        var invalid = permissions.Validate(file);
        if (invalid != null)
        {
            return invalid;
        }

        var current = File.ReadAllBytes(path);
        var encoding = EncodingOf(current);
        var currentText = encoding.GetString(current.AsSpan(encoding.Preamble.Length));
        if (currentText != change.Original || originals.TryGetValue(path, out var original) && !current.AsSpan().SequenceEqual(original))
        {
            return $"Source changed since planning: '{path}'.";
        }

        var text = encoding.GetBytes(change.Text);
        batch.Add(new StagedChange { Path = path, Original = current, Planned = [.. encoding.Preamble, .. text] });
        return null;
    }

    private string? PlanNew(string path, SourceChange change, List<StagedChange> batch)
    {
        if (Path.Exists(path) || new FileInfo(path).LinkTarget != null)
        {
            return $"File already exists: '{path}'.";
        }

        var encoding = change.EncodingSource == null
            ? new UTF8Encoding(false, true)
            : SourceEncoding(change.EncodingSource);
        var content = encoding.GetBytes(change.Text);
        byte[] bytes = [.. encoding.Preamble, .. content];
        batch.Add(new StagedChange { Path = path, Planned = bytes });
        return null;
    }

    private void Stage(StagedChange item)
    {
        var directory = new FileInfo(item.Path).Directory ?? throw new IOException("Missing destination folder.");
        directory.Create();
        var temporary = Path.Combine(directory.FullName, $".editbear-{Guid.NewGuid():N}.tmp");
        using var stream = permissions.CreateStage(temporary);
        item.TemporaryPath = temporary;
        stream.Write(item.Planned);
        stream.Flush();
        permissions.Preserve(item.Original == null ? null : item.Path, temporary);
    }

    private string? CheckOriginal(StagedChange item)
    {
        if (item.Original == null)
        {
            return Path.Exists(item.Path) ? $"File already exists: '{item.Path}'." : null;
        }

        var file = new FileInfo(item.Path);
        var invalid = permissions.Validate(file);
        if (invalid != null)
        {
            return invalid;
        }

        var bytes = File.ReadAllBytes(item.Path);
        return bytes.AsSpan().SequenceEqual(item.Original) ? null : $"Source changed since planning: '{item.Path}'.";
    }

    private string? Commit(StagedChange item)
    {
        var failure = CheckOriginal(item);
        if (failure != null)
        {
            return failure;
        }

        var temporary = item.TemporaryPath ?? throw new IOException("Missing staged file.");
        if (item.Original != null && !permissions.Matches(item.Path, temporary))
        {
            return $"Permissions changed since staging: '{item.Path}'.";
        }

        File.Move(temporary, item.Path, overwrite: item.Original != null);
        item.TemporaryPath = null;
        var bytes = File.ReadAllBytes(item.Path);
        return bytes.AsSpan().SequenceEqual(item.Planned) ? null : $"Verification failed for '{item.Path}'.";
    }

    private void CleanUp(string? path)
    {
        if (path == null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Preserve the original failure when a staged file is already inaccessible
        }
    }

    private Encoding SourceEncoding(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!originals.TryGetValue(fullPath, out var snapshot))
        {
            snapshot = File.ReadAllBytes(fullPath);
        }

        return EncodingOf(snapshot);
    }

    private Encoding EncodingOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith<byte>([0xFF, 0xFE, 0, 0]))
        {
            return new UTF32Encoding(false, true, true);
        }

        if (bytes.StartsWith<byte>([0, 0, 0xFE, 0xFF]))
        {
            return new UTF32Encoding(true, true, true);
        }

        if (bytes.StartsWith<byte>([0xFE, 0xFF]))
        {
            return new UnicodeEncoding(true, true, true);
        }

        if (bytes.StartsWith<byte>([0xFF, 0xFE]))
        {
            return new UnicodeEncoding(false, true, true);
        }

        var hasPreamble = bytes.StartsWith<byte>([0xEF, 0xBB, 0xBF]);
        return new UTF8Encoding(hasPreamble, true);
    }
}
