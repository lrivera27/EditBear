namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesUseCase(FileTraversal traversal)
    : IUseCase<LookupRequest, DiscoverLookupFilesResult>
{
    public Result<DiscoverLookupFilesResult> Execute(LookupRequest request)
    {
        var files = new DiscoverLookupFilesResult { Request = request };

        // Explicit projects have their own bounded discovery and link checks
        if (request.Project != null)
        {
            return new Result<DiscoverLookupFilesResult>.Success(files);
        }

        var root = request.ScanPath;

        if (File.Exists(root) && IsSource(root))
        {
            files.Paths.Add(root);

            return new Result<DiscoverLookupFilesResult>.Success(files);
        }

        if (!Directory.Exists(root))
        {
            return new Result<DiscoverLookupFilesResult>.Failure(
                $"Choose an existing directory or .cs or .vb file. Received '{root}'.");
        }

        try
        {
            var entries = traversal.Enumerate(request.ScanRoot, request.ScanScope, request.ExcludeTests);
            var paths = entries.Select(file => file.FullName);
            files.Paths.AddRange(paths);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(exception.Message);
        }

        return new Result<DiscoverLookupFilesResult>.Success(files);
    }

    private bool IsSource(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();

        return extension is ".cs" or ".vb";
    }
}
