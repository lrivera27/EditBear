using System.Text.Json;
using System.Xml;

namespace EditBear.EditSource;

internal static class LocalReference
{
    internal static bool CannotRead(Exception error)
    {
        return error is JsonException or XmlException or KeyNotFoundException or InvalidOperationException
            or IOException or UnauthorizedAccessException or InvalidDataException or BadImageFormatException
            or ArgumentException or NotSupportedException or FormatException or OverflowException;
    }

    internal static IReadOnlyList<TResult?> ReadInOrder<TEntry, TResult>(
        IReadOnlyList<TEntry> entries,
        Func<TEntry, TResult?> read) where TResult : class
    {
        // Each package can hold two streams and an archive. Bound concurrent reads and keep manifest order
        const int maximumReaders = 4;
        var options = new ParallelOptions { MaxDegreeOfParallelism = maximumReaders };
        var results = new TResult?[entries.Count];
        Parallel.For(0, entries.Count, options, index =>
        {
            try
            {
                results[index] = read(entries[index]);
            }
            catch (Exception error) when (CannotRead(error))
            {
                results[index] = null;
            }
        });

        return results;
    }

    internal static bool HasLinkedAncestor(DirectoryInfo directory)
    {
        for (var folder = directory; folder != null; folder = folder.Parent)
        {
            if (!folder.Exists || Linked(folder))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool Linked(FileSystemInfo entry)
    {
        return entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    internal static JsonDocument ReadJson(FileInfo file)
    {
        using var stream = file.OpenRead();
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
        return JsonDocument.Parse(stream, options);
    }

    internal static bool IsName(string name)
    {
        return name.Length > 0 && !name.EndsWith('.')
            && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '+');
    }

    internal static DirectoryInfo? Child(DirectoryInfo parent, string name)
    {
        if (!IsName(name))
        {
            return null;
        }

        var path = Path.Combine(parent.FullName, name);
        var directory = new DirectoryInfo(path);
        return directory.Exists && !Linked(directory) ? directory : null;
    }

    internal static FileInfo? FileIn(DirectoryInfo directory, string name)
    {
        if (!IsName(name))
        {
            return null;
        }

        var path = Path.Combine(directory.FullName, name);
        var file = new FileInfo(path);
        return file.Exists && !Linked(file) ? file : null;
    }
}
