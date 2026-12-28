using System.Buffers;

namespace EditBear.Writing;

internal class FileContents(CheckPermissions permissions)
{
    private const int StackBytes = 2048;
    private const int MaxBufferBytes = 64 * 1024;

    public string? CheckOriginal(FileInfo file, byte[]? expected)
    {
        if (expected == null)
            return permissions.Validate(file);

        var invalid = permissions.CheckTarget(file);

        if (invalid != null)
            return invalid;

        // Check the Windows permissions and bytes on the same freshly opened file
        using var source = Open(file);
        var denied = permissions.CheckWindowsAccess(file, source);

        if (denied != null)
            return denied;

        return Matches(source, expected) ? null : $"Source changed since planning: '{file.FullName}'.";
    }

    public bool Matches(FileInfo file, ReadOnlySpan<byte> expected)
    {
        using var stream = Open(file);

        return Matches(stream, expected);
    }

    private FileStream Open(FileInfo file)
    {
        return new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
    }

    private bool Matches(FileStream stream, ReadOnlySpan<byte> expected)
    {
        if (stream.Length != expected.Length)
            return false;

        if (expected.Length <= StackBytes)
            return Compare(stream, expected, stackalloc byte[StackBytes]);

        var capacity = Math.Min(expected.Length, MaxBufferBytes);
        var rented = ArrayPool<byte>.Shared.Rent(capacity);

        try
        {
            var buffer = rented.AsSpan(0, capacity);

            return Compare(stream, expected, buffer);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented, clearArray: true);
        }
    }

    private bool Compare(FileStream stream, ReadOnlySpan<byte> expected, Span<byte> buffer)
    {
        while (!expected.IsEmpty)
        {
            var count = stream.Read(buffer);
            var ended = count == 0;
            var grew = count > expected.Length;

            if (ended || grew)
                return false;

            var actual = buffer[..count];

            if (!expected[..count].SequenceEqual(actual))
                return false;

            expected = expected[count..];
        }

        // Also check an initially empty file and growth after the length check
        return stream.Read(buffer[..1]) == 0;
    }
}
