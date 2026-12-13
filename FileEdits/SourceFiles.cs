namespace EditBear.FileEdits;

internal static class SourceFiles
{
    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", "bin", "obj", "node_modules",
    };

    internal static string Read(string path)
    {
        try
        {
            return FileContent.Decode(File.ReadAllBytes(path), out _);
        }
        catch (System.Text.DecoderFallbackException)
        {
            throw new IOException($"Unsupported encoding in '{path}'.");
        }
    }

    internal static bool IsSource(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".vb";
    }

    internal static IEnumerable<FileInfo> Enumerate(DirectoryInfo directory, Func<string, bool>? include = null)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos().OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            if (entry is FileInfo file && (include ?? IsSource)(file.Name))
            {
                yield return file;
            }

            if (entry is DirectoryInfo child && !IgnoredDirectories.Contains(child.Name))
            {
                foreach (var source in Enumerate(child, include))
                {
                    yield return source;
                }
            }
        }
    }
}
