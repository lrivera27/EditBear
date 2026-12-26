namespace EditBear.Discovery;

public class DiscoverFilesUseCase<TRequest>(TestFileNames testFileNames)
    : IUseCase<TRequest, DiscoverFilesResult<TRequest>> where TRequest : IFileSearch
{
    private const string CheckoutMarker = ".git";
    private readonly HashSet<string> ignoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".vs", ".claude", "bin", "obj", "node_modules",
    };

    public Result<DiscoverFilesResult<TRequest>> Execute(TRequest request)
    {
        var path = request.ScanPath;

        // An explicitly named source file takes precedence over directory filters
        if (path.HasSourceFileExtension() && File.Exists(path))
        {
            var file = new FileInfo(path);
            var selection = new DiscoverFilesResult<TRequest> { Request = request, Files = [file] };

            return new Result<DiscoverFilesResult<TRequest>>.Success(selection);
        }

        // Reject invalid paths before handing a file sequence to the caller
        if (!Directory.Exists(path))
        {
            return new Result<DiscoverFilesResult<TRequest>>.Failure(
                $"Choose an existing directory or .cs or .vb file. Received '{path}'.");
        }

        // Read directory entries only as the caller requests files
        var directory = new DirectoryInfo(path);
        var files = EnumerateFiles(directory, request.ScanScope, request.ExcludeTests);
        var result = new DiscoverFilesResult<TRequest> { Request = request, Files = files };

        return new Result<DiscoverFilesResult<TRequest>>.Success(result);
    }

    private IEnumerable<FileInfo> EnumerateFiles(DirectoryInfo directory, SourceScope scope, bool excludeTests)
    {
        // A workspace map can visit sibling repos. Focus stays in one checkout
        if (scope == SourceScope.Workspace && InsideCheckout(directory))
        {
            scope = SourceScope.Checkout;
        }

        var entries = ReadEntries(directory, excludeTests);

        foreach (var file in Walk(entries, scope, excludeTests))
        {
            yield return file;
        }
    }

    private IReadOnlyList<FileSystemInfo> ReadEntries(DirectoryInfo directory, bool excludeTests)
    {
        if (excludeTests && testFileNames.IsTestDirectory(directory.Name))
        {
            return [];
        }

        return directory.GetFileSystemInfos();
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
            if (ShouldExclude(entry, excludeTests))
            {
                continue;
            }

            if (entry is FileInfo file)
            {
                yield return file;

                continue;
            }

            if (entry is not DirectoryInfo child)
            {
                continue;
            }

            var children = ReadEntries(child, excludeTests);
            var checkout = children.Any(IsCheckoutMarker);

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

    private bool ShouldExclude(FileSystemInfo entry, bool excludeTests)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return true;
        }

        if (IsCheckoutMarker(entry))
        {
            return true;
        }

        if (entry is DirectoryInfo directory)
        {
            return ignoredDirectories.Contains(directory.Name);
        }

        return excludeTests && entry is FileInfo file && testFileNames.IsTestFile(file);
    }

    private bool IsCheckoutMarker(FileSystemInfo entry)
    {
        return entry.Name.Equals(CheckoutMarker, StringComparison.OrdinalIgnoreCase);
    }

    private bool ContainsOnlyTestProjects(IReadOnlyList<FileSystemInfo> entries)
    {
        // Shared folders can also contain a production project
        var foundProject = false;

        foreach (var file in entries.OfType<FileInfo>())
        {
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            var projectFile = file.Extension.ToLowerInvariant() is ".csproj" or ".vbproj";

            if (!projectFile)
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

    private bool IsCheckoutRoot(DirectoryInfo directory)
    {
        var marker = Path.Combine(directory.FullName, CheckoutMarker);

        return Path.Exists(marker);
    }
}
