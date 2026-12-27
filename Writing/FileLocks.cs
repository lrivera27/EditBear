using System.Security.Cryptography;
using System.Text;

namespace EditBear.Writing;

internal class FileLocks : IDisposable
{
    private const string CurrentPrefix = "EditBear-";
    private const string PreviousPrefix = "EditBear.FileExtraction.";
    private readonly List<Mutex> handles = [];
    private readonly HashSet<string> targets = new(SourcePaths.Comparer);
    private readonly Dictionary<string, string> directories = new(StringComparer.Ordinal);

    public string? ProtectPlanning(IEnumerable<string> paths)
    {
        // A Windows read can block another editor's pending replacement
        if (!OperatingSystem.IsWindows())
            return null;

        try
        {
            var unique = paths
                .Select(path => Path.GetFullPath(path))
                .Distinct(SourcePaths.Comparer);

            return Acquire(unique);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not lock the affected files. {exception.Message}";
        }
    }

    public string? Acquire(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            var busy = Acquire(path);

            if (busy != null)
                return busy;
        }

        return null;
    }

    public string? Acquire(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var identity = Identity(fullPath);

        if (!targets.Add(identity))
            return $"Duplicate target '{fullPath}'.";

        return Claim(fullPath, identity);
    }

    public string? AcquireRequired(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var identity = Identity(fullPath);

        if (targets.Contains(identity))
            return $"A required file is also a write target: '{fullPath}'.";

        return Claim(fullPath, identity);
    }

    private string? Claim(string fullPath, string identity)
    {
        var suffix = LockSuffix(identity);
        var busy = Acquire(CurrentPrefix + suffix, fullPath);

        if (busy != null || !OperatingSystem.IsWindows())
            return busy;

        // Existing Windows installations still claim the earlier mutex name
        busy = Acquire(PreviousPrefix + suffix, fullPath);

        if (busy != null || SourcePaths.Comparer.Equals(fullPath, identity))
            return busy;

        // Earlier Zero builds hashed verbatim paths before resolving aliases
        var original = LockSuffix(fullPath);

        return Acquire(CurrentPrefix + original, fullPath);
    }

    private string LockSuffix(string path)
    {
        var key = path.ToUpperInvariant();
        var bytes = Encoding.UTF8.GetBytes(key);
        var digest = SHA256.HashData(bytes);

        return Convert.ToHexString(digest);
    }

    private string Identity(string fullPath)
    {
        if (!OperatingSystem.IsWindows())
            return fullPath;

        var ordinary = NormalizeDevicePath(fullPath);
        var parent = Path.GetDirectoryName(ordinary);

        if (parent == null)
            return ordinary;

        var directory = ResolveDirectory(parent);
        var file = Path.GetFileName(ordinary);

        return Path.Combine(directory, file);
    }

    private string NormalizeDevicePath(string path)
    {
        var device = path.StartsWith(@"\\?\", StringComparison.Ordinal)
            || path.StartsWith(@"\\.\", StringComparison.Ordinal)
            || path.StartsWith(@"\??\", StringComparison.Ordinal);

        if (!device)
            return path;

        var ordinary = path[4..];

        if (ordinary.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))
            ordinary = @"\\" + ordinary[4..];

        if (!Path.IsPathFullyQualified(ordinary))
            return path;

        // Verbatim names ending in dots or spaces need their original spelling
        var parts = ordinary.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);

        if (parts.Any(part => part.EndsWith('.') || part.EndsWith(' ')))
            return path;

        return Path.GetFullPath(ordinary);
    }

    private string ResolveDirectory(string path)
    {
        if (directories.TryGetValue(path, out var resolved))
            return resolved;

        var parent = Path.GetDirectoryName(path);

        if (parent == null)
            return path;

        var directory = ResolveDirectory(parent);
        var segment = Path.GetFileName(path);
        resolved = Path.Combine(directory, segment);
        var info = new DirectoryInfo(resolved);

        if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)
            && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
            resolved = NormalizeDevicePath(target.FullName);

        directories[path] = resolved;

        return resolved;
    }

    private string? Acquire(string name, string path)
    {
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
            // Ownership transferred to us. Recheck file contents under the lock
        }

        handles.Add(handle);

        return null;
    }

    public void Dispose()
    {
        foreach (var handle in handles)
        {
            handle.ReleaseMutex();
            handle.Dispose();
        }
    }
}
