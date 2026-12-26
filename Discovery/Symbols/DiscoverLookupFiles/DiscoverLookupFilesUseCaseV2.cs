namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesUseCaseV2(FileTraversal traversal)
    : IUseCase<LookupRequest, DiscoverLookupFilesResult>
{
    public Result<DiscoverLookupFilesResult> Execute(LookupRequest request)
    {
        // Check that the lookup can run without compiling a project
        if (!request.IsNameLookup)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(
                "Name lookup requires an unqualified search without a project.");
        }

        List<string>? paths;

        try
        {
            // Find the requested file or scan the directory for C# and VB files
            paths = traversal.FindSourcePaths(request.Path, request.ScanScope, request.ExcludeTests);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(error.Message);
        }

        if (paths == null)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(
                $"Choose an existing directory or .cs or .vb file. Received '{request.Path}'.");
        }

        // Pass the selected paths and original lookup options to the reader
        var files = new DiscoverLookupFilesResult { Request = request, Paths = paths };

        return new Result<DiscoverLookupFilesResult>.Success(files);
    }
}
