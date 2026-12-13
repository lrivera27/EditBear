namespace EditBear.FileEdits;

internal class FilePathIdentity
{
    private readonly Dictionary<string, string> _directories = new(StringComparer.Ordinal);
    private readonly bool _rejectUnmappedDevicePaths;

    public FilePathIdentity(bool rejectUnmappedDevicePaths)
    {
        _rejectUnmappedDevicePaths = rejectUnmappedDevicePaths;
    }

    public string GetFilePath(string path)
    {
        var fullPath = NormalizeDevicePath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (directory is null)
        {
            return fullPath;
        }

        var resolvedDirectory = GetDirectoryPath(directory);
        var fileName = Path.GetFileName(fullPath);
        return Path.Combine(resolvedDirectory, fileName);
    }

    private string GetDirectoryPath(string path)
    {
        if (_directories.TryGetValue(path, out var knownPath))
        {
            return knownPath;
        }

        var parent = Path.GetDirectoryName(path);
        if (parent is null)
        {
            return path;
        }

        var resolvedParent = GetDirectoryPath(parent);
        var directoryName = Path.GetFileName(path);
        var directoryPath = Path.Combine(resolvedParent, directoryName);
        var directory = new DirectoryInfo(directoryPath);
        // Restricted workspaces may allow traversal but deny opening an ordinary ancestor
        if (directory.Exists
            && directory.Attributes.HasFlag(FileAttributes.ReparsePoint)
            && directory.ResolveLinkTarget(returnFinalTarget: true) is { } target)
        {
            var targetPath = NormalizeDevicePath(target.FullName);
            directoryPath = GetDirectoryPath(targetPath);
        }

        _directories.Add(path, directoryPath);
        return directoryPath;
    }

    private string NormalizeDevicePath(string path)
    {
        var isDevicePath = path.StartsWith(@"\\?\", StringComparison.Ordinal)
            || path.StartsWith(@"\\.\", StringComparison.Ordinal)
            || path.StartsWith(@"\??\", StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows() || !isDevicePath)
        {
            return path;
        }

        var devicePath = path[4..];
        if (devicePath.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))
        {
            devicePath = @"\\" + devicePath[4..];
        }

        var hasOrdinarySpelling = Path.IsPathFullyQualified(devicePath);
        if (_rejectUnmappedDevicePaths && !hasOrdinarySpelling)
        {
            throw new NotSupportedException($"Use a drive-letter or UNC path in place of '{path}'.");
        }

        if (!hasOrdinarySpelling)
        {
            return path;
        }

        var hasVerbatimOnlyComponent = HasVerbatimOnlyComponent(devicePath);
        if (_rejectUnmappedDevicePaths && hasVerbatimOnlyComponent)
        {
            throw new NotSupportedException($"Use directory and file names without trailing dots or spaces in place of '{path}'.");
        }

        if (hasVerbatimOnlyComponent)
        {
            return path;
        }

        return Path.GetFullPath(devicePath);
    }

    private static bool HasVerbatimOnlyComponent(string path)
    {
        var root = Path.GetPathRoot(path) ?? string.Empty;
        var components = path[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return components.Any(component => component.EndsWith('.') || component.EndsWith(' '));
    }
}
