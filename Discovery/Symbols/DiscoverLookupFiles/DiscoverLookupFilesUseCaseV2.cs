using System.Xml;

namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesUseCaseV2(FileTraversal traversal, ProjectSettings settings)
    : IUseCase<LookupRequest, DiscoverLookupFilesResult>
{
    public Result<DiscoverLookupFilesResult> Execute(LookupRequest request)
    {
        // Position-based definitions use a separate project workflow
        if (request.IsDefinition || request.Project != null)
        {
            return new Result<DiscoverLookupFilesResult>.Failure("Expected a symbol search without an explicit project.");
        }

        List<string>? paths;
        bool implicitUsings;

        try
        {
            // Collect source and project paths in one traversal
            paths = traversal.FindLookupPaths(request.Path, request.ScanScope, request.ExcludeTests);

            // Only qualified searches need the project's implicit imports
            implicitUsings = paths != null && request.RequiresBinding && paths.Any(settings.UsesImplicitUsings);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(error.Message);
        }

        if (paths == null)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(
                $"Choose an existing directory or .cs or .vb file. Received '{request.Path}'.");
        }

        // Pass only source files to the reader
        var files = new DiscoverLookupFilesResult
        {
            Request = request,
            Paths = paths.Where(path => path.HasSourceFileExtension()).ToList(),
            ImplicitUsings = implicitUsings
        };

        return new Result<DiscoverLookupFilesResult>.Success(files);
    }
}
