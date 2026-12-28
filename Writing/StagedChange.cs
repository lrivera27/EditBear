namespace EditBear.Writing;

internal class StagedChange(CheckPermissions permissions, IReadOnlyDictionary<string, string> requiredFiles) : IDisposable
{
    private string? temporaryPath;

    public required string Path { get; init; }
    public required byte[] Planned { get; init; }
    public byte[]? Original { get; init; }
    public bool Replaced { get; private set; }

    public void Stage()
    {
        var directory = new FileInfo(Path).Directory ?? throw new IOException("Missing destination folder.");

        if (Original == null)
            directory.Create();

        var sibling = System.IO.Path.Combine(directory.FullName, $".editbear-{Guid.NewGuid():N}.tmp");
        using var stream = permissions.CreateStage(sibling);
        temporaryPath = sibling;
        stream.Write(Planned);
        stream.Flush();
        permissions.Preserve(Original == null ? null : Path, sibling);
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

        var file = new FileInfo(Path);
        var invalid = permissions.Validate(file);

        if (invalid != null)
            return invalid;

        var bytes = File.ReadAllBytes(Path);

        return bytes
            .AsSpan()
            .SequenceEqual(Original) ? null : $"Source changed since planning: '{Path}'.";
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

    public string? Verify(byte[] bytes)
    {
        return bytes
            .AsSpan()
            .SequenceEqual(Planned) ? null : $"Verification failed for '{Path}'.";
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
