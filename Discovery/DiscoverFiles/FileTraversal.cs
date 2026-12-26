namespace EditBear.Discovery;

public class FileTraversal(TestFileNames testFileNames)
{
    private const string CheckoutMarker = ".git";
    private readonly HashSet<string> ignoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".vs", ".claude", "bin", "obj", "node_modules",
    };

    public List<string>? FindLookupPaths(string path, SourceScope scope, bool excludeTests)
    {
        if (File.Exists(path) && path.HasSourceFileExtension())
        {
            return [path];
        }

        // An empty directory is valid. Only an invalid path returns null
        if (!Directory.Exists(path))
        {
            return null;
        }

        var directory = new DirectoryInfo(path);

        return Enumerate(directory, scope, excludeTests)
            .Select(file => file.FullName)
            .Where(path => path.HasSourceFileExtension() || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public IEnumerable<FileInfo> Enumerate(DirectoryInfo directory, SourceScope scope, bool excludeTests = false)
    {
        // A workspace map can visit sibling repos. Focus stays in one checkout
        if (scope == SourceScope.Workspace && InsideCheckout(directory))
        {
            scope = SourceScope.Checkout;
        }

        if (excludeTests && testFileNames.IsTestDirectory(directory.Name))
        {
            yield break;
        }

        var entries = directory.GetFileSystemInfos();
        foreach (var file in Walk(entries, scope, excludeTests))
        {
            yield return file;
        }
    }

    private IEnumerable<FileInfo> Walk(
        IReadOnlyList<FileSystemInfo> entries,
        SourceScope scope,
        bool excludeTests)
    {
        if (excludeTests && ContainsOnlyTestProjects(entries))
        {
            yield break;
        }

        foreach (var entry in entries.OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || entry.Name.Equals(CheckoutMarker, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (entry is FileInfo file && (!excludeTests || !testFileNames.IsTestFile(file)))
            {
                yield return file;
                continue;
            }

            if (entry is not DirectoryInfo child || ignoredDirectories.Contains(child.Name))
            {
                continue;
            }

            if (excludeTests && testFileNames.IsTestDirectory(child.Name))
            {
                continue;
            }

            var children = child.GetFileSystemInfos();
            var checkout = children.Any(item => item.Name.Equals(CheckoutMarker, StringComparison.OrdinalIgnoreCase));
            if (checkout && scope != SourceScope.Workspace)
            {
                continue;
            }

            var childScope = checkout ? SourceScope.Checkout : scope;
            foreach (var source in Walk(children, childScope, excludeTests))
            {
                yield return source;
            }
        }
    }

    private bool ContainsOnlyTestProjects(IReadOnlyList<FileSystemInfo> entries)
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
            if (!testFileNames.IsTestDirectory(name))
            {
                return false;
            }

            foundProject = true;
        }

        return foundProject;
    }

    private bool IsCheckoutRoot(DirectoryInfo directory)
    {
        var marker = Path.Combine(directory.FullName, CheckoutMarker);
        return Path.Exists(marker);
    }

    private bool InsideCheckout(DirectoryInfo directory)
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
}
