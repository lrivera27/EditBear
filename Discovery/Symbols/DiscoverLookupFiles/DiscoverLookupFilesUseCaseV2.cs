namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesUseCaseV2(FileTraversal traversal)
    : IUseCase<LookupRequest, DiscoverLookupFilesResult>
{
    public Result<DiscoverLookupFilesResult> Execute(LookupRequest request)
    {
        if (!request.IsNameLookup)
        {
            return new Result<DiscoverLookupFilesResult>.Failure("Name lookup requires an unqualified search without a project.");
        }

        try
        {
            var paths = traversal.FindSourcePaths(request.Path, request.ScanScope, request.ExcludeTests);

            if (paths == null)
            {
                return new Result<DiscoverLookupFilesResult>.Failure(
                    $"Choose an existing directory or .cs or .vb file. Received '{request.Path}'.");
            }

            var files = new DiscoverLookupFilesResult { Request = request, Paths = paths };

            return new Result<DiscoverLookupFilesResult>.Success(files);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(error.Message);
        }
    }
}
