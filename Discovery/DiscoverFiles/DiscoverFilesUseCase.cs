namespace EditBear.Discovery;

public class DiscoverFilesUseCase
{
    private const string CheckoutMarker = ".git";
    private readonly HashSet<string> ignoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".vs", ".claude", "bin", "obj", "node_modules",
    };

    public IEnumerable<FileInfo> Execute(DirectoryInfo directory, SourceScope scope)
    {
        // A workspace map can visit sibling repos. Focus stays in one checkout
        if (scope == SourceScope.Workspace && InsideCheckout(directory))
        {
            scope = SourceScope.Checkout;
        }

        var entries = directory.GetFileSystemInfos();
        foreach (var file in Walk(entries, scope))
        {
            yield return file;
        }
    }

    private IEnumerable<FileInfo> Walk(IReadOnlyList<FileSystemInfo> entries, SourceScope scope)
    {
        foreach (var entry in entries.OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || entry.Name.Equals(CheckoutMarker, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (entry is FileInfo file)
            {
                yield return file;
                continue;
            }

            if (entry is not DirectoryInfo child || ignoredDirectories.Contains(child.Name))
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
            foreach (var source in Walk(children, childScope))
            {
                yield return source;
            }
        }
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
