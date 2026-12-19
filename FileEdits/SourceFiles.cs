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
        var source = ReadIfSupported(path);
        return source ?? throw new IOException($"Unsupported encoding in '{path}'.");
    }

    internal static string? ReadIfSupported(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try
        {
            return FileContent.Decode(bytes);
        }
        catch (System.Text.DecoderFallbackException)
        {
            return null;
        }
    }

    internal static string ValidateWritableSource(string sourcePath)
    {
        var file = new FileInfo(sourcePath);
        if (!file.Exists)
        {
            return $"Choose an existing source file. Could not find '{sourcePath}'.";
        }

        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return $"Choose a regular source file. Received '{sourcePath}'.";
        }

        if (file.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            return $"Choose a writable source file. Received '{sourcePath}'.";
        }

        return FileWriter.ValidateReplacement(file);
    }

    internal static bool IsSource(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".vb";
    }

    internal static IEnumerable<FileInfo> Enumerate(
        DirectoryInfo directory,
        Func<string, bool>? include = null,
        SourceScope scope = SourceScope.Workspace,
        bool excludeTests = false)
    {
        // A workspace map or name search can visit sibling repos. A compilation must stay in one checkout
        if (scope == SourceScope.Workspace && InsideCheckout(directory))
        {
            scope = SourceScope.Checkout;
        }

        if (excludeTests && IsTestDirectory(directory.Name))
        {
            return [];
        }

        var entries = directory.GetFileSystemInfos();
        return Walk(entries, include ?? IsSource, scope, excludeTests);
    }

    private static IEnumerable<FileInfo> Walk(
        IReadOnlyList<FileSystemInfo> entries,
        Func<string, bool> include,
        SourceScope scope,
        bool excludeTests)
    {
        if (excludeTests && ContainsOnlyTestProjects(entries))
        {
            yield break;
        }

        foreach (var entry in entries.OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            if (entry is FileInfo file && include(file.Name) && (!excludeTests || !IsTestFile(file)))
            {
                yield return file;
            }

            if (entry is not DirectoryInfo child || IgnoredDirectories.Contains(child.Name))
            {
                continue;
            }

            if (excludeTests && IsTestDirectory(child.Name))
            {
                continue;
            }

            var children = child.GetFileSystemInfos();
            var checkout = children.Any(item => item.Name.Equals(".git", StringComparison.OrdinalIgnoreCase));
            if (checkout && scope != SourceScope.Workspace)
            {
                continue;
            }

            if (scope == SourceScope.Project && children.Any(IsCSharpProject))
            {
                continue;
            }

            var childScope = checkout ? SourceScope.Checkout : scope;
            foreach (var source in Walk(children, include, childScope, excludeTests))
            {
                yield return source;
            }
        }
    }

    internal static bool IsTestDirectory(string name)
    {
        var suffix = name[(name.LastIndexOf('.') + 1)..];
        return suffix.ToLowerInvariant() is "test" or "tests" or "unittest" or "unittests";
    }

    private static bool ContainsOnlyTestProjects(IReadOnlyList<FileSystemInfo> entries)
    {
        // Shared folders can also contain a production project
        var foundProject = false;
        foreach (var file in entries.OfType<FileInfo>())
        {
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || file.Extension.ToLowerInvariant() is not (".csproj" or ".vbproj"))
            {
                continue;
            }

            var name = Path.GetFileNameWithoutExtension(file.Name);
            if (!IsTestDirectory(name))
            {
                return false;
            }

            foundProject = true;
        }

        return foundProject;
    }

    internal static bool IsTestFile(FileInfo file)
    {
        var name = Path.GetFileNameWithoutExtension(file.Name);
        return IsTestDirectory(name) || name.EndsWith("Tests", StringComparison.Ordinal)
            || name.EndsWith("Test", StringComparison.Ordinal);
    }

    internal static bool IsCheckoutRoot(DirectoryInfo directory)
    {
        var marker = Path.Combine(directory.FullName, ".git");
        return Path.Exists(marker);
    }

    private static bool InsideCheckout(DirectoryInfo directory)
    {
        for (var current = directory; current != null; current = current.Parent)
        {
            if (IsCheckoutRoot(current))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsCSharpProject(FileSystemInfo entry)
    {
        return entry is FileInfo && entry.Extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase);
    }
}
