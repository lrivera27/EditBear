namespace EditBear.FileEdits;

internal static class SourceFiles
{
    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".claude", "bin", "obj", "node_modules",
    };

    // Callers consume each result or failure in file order, even when later files finish first
    internal static Exception?[] AnalyzeInParallel(int count, Action<int> analyze)
    {
        var failures = new Exception?[count];
        if (count == 1)
        {
            Run(0, null);
            return failures;
        }

        Parallel.For(0, count, Run);
        return failures;

        void Run(int index, ParallelLoopState? loop)
        {
            try
            {
                analyze(index);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException
                or ArgumentException or NotSupportedException)
            {
                failures[index] = error;
                loop?.Break();
            }
        }
    }

    internal static string Read(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            return FileContent.Decode(bytes);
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
