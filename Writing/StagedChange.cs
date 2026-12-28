using System.Text;

namespace EditBear.Writing;

internal class StagedChange : IDisposable
{
    private readonly CheckPermissions permissions;
    private readonly FileContents contents;
    private readonly IReadOnlyDictionary<string, string> requiredFiles;
    private readonly Encoding encoding;
    private readonly string text;
    private string? temporaryPath;
    private byte[]? planned;

    public int ByteCount { get; }
    public required FileInfo Target { get; init; }
    public string Path => Target.FullName;
    public byte[]? Original { get; init; }
    public bool Replaced { get; private set; }

    public StagedChange(
        CheckPermissions permissions,
        FileContents contents,
        SourceChange change,
        Encoding encoding)
    {
        this.permissions = permissions;
        this.contents = contents;
        this.encoding = encoding;
        text = change.Text;
        requiredFiles = change.RequiredFiles;

        // Strict encoders reject invalid text before any file in the batch can be staged
        var contentBytes = encoding.GetByteCount(text);
        var prefixBytes = encoding.Preamble.Length;

        if (contentBytes > Array.MaxLength - prefixBytes)
            throw new IOException($"Encoded source is too large: '{change.Path}'.");

        ByteCount = prefixBytes + contentBytes;
    }

    public void Stage(byte[] buffer)
    {
        planned = buffer;
        var bytes = Encode(buffer);
        var directory = Target.DirectoryName ?? throw new IOException("Missing destination folder.");

        if (Original == null)
            Directory.CreateDirectory(directory);

        var sibling = System.IO.Path.Combine(directory, $".editbear-{Guid.NewGuid():N}.tmp");
        using var stream = permissions.CreateStage(sibling);
        temporaryPath = sibling;
        stream.Write(bytes);
        stream.Flush();
        permissions.Preserve(Original == null ? null : Path, sibling);
    }

    private ReadOnlySpan<byte> Encode(byte[] buffer)
    {
        var bytes = buffer.AsSpan(0, ByteCount);
        var prefix = encoding.Preamble;
        prefix.CopyTo(bytes);
        var content = bytes[prefix.Length..];
        var written = encoding.GetBytes(text, content);

        if (written != content.Length)
            throw new IOException($"Could not encode '{Path}'.");

        return bytes;
    }

    public string? CheckOriginal()
    {
        // A reused destination must still contain the text being removed elsewhere
        foreach (var required in requiredFiles)
        {
            var linkedParent = permissions.CheckParents(required.Key);

            if (linkedParent != null)
                return linkedParent;

            var input = new FileInfo(required.Key);

            if (!input.Exists || input.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return $"Source changed since planning: '{required.Key}'.";

            var snapshot = File.ReadAllBytes(input.FullName);
            var encoding = SourceEncoding.Detect(snapshot);
            var content = snapshot.AsSpan(encoding.Preamble.Length);

            if (encoding.GetString(content) != required.Value)
                return $"Source changed since planning: '{required.Key}'.";
        }

        if (Original == null)
            return System.IO.Path.Exists(Path) ? $"File already exists: '{Path}'." : null;

        return contents.CheckOriginal(Target, Original);
    }

    public string? Replace()
    {
        // The target can change between batch preflight and its own replacement
        var failure = CheckOriginal();

        if (failure != null)
            return failure;

        var temporary = temporaryPath ?? throw new IOException("Missing staged file.");

        if (Original != null && !permissions.Matches(Path, temporary))
            return $"Permissions changed since staging: '{Path}'.";

        File.Move(temporary, Path, overwrite: Original != null);
        temporaryPath = null;
        Replaced = true;

        return null;
    }

    public string? Verify()
    {
        var buffer = planned ?? throw new IOException("Missing staged bytes.");
        var bytes = buffer.AsSpan(0, ByteCount);

        return contents.Matches(Target, bytes) ? null : $"Verification failed for '{Path}'.";
    }

    public byte[] ReleaseBuffer()
    {
        var buffer = planned ?? throw new InvalidOperationException("No buffer assigned to this change.");
        planned = null;

        return buffer;
    }

    public void Dispose()
    {
        if (temporaryPath == null)
            return;

        try
        {
            File.Delete(temporaryPath);
            temporaryPath = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Preserve the original failure when a staged file is already inaccessible
        }
    }
}
