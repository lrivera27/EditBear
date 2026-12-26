using System.Xml;

namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesUseCase(
    FileTraversal traversal,
    ProjectSettings settings,
    ProjectDiscovery projects) : IUseCase<LookupRequest, DiscoverLookupFilesResult>
{
    public Result<DiscoverLookupFilesResult> Execute(LookupRequest request)
    {
        if (request.Project != null && !request.IsDefinition)
        {
            return new Result<DiscoverLookupFilesResult>.Failure("Only definition accepts an explicit project.");
        }

        try
        {
            // Resolve the caller and its library for an explicit project
            if (request.Project != null)
            {
                return DiscoverProject(request, request.Project);
            }

            // Collect source files and implicit imports from the search root
            return DiscoverSources(request);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(error.Message);
        }
    }

    private Result<DiscoverLookupFilesResult> DiscoverProject(LookupRequest request, string project)
    {
        var files = new DiscoverLookupFilesResult { Request = request };
        var error = projects.Collect(files, project);

        if (error != null)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(error);
        }

        return new Result<DiscoverLookupFilesResult>.Success(files);
    }

    private Result<DiscoverLookupFilesResult> DiscoverSources(LookupRequest request)
    {
        // Collect source and project paths in one traversal
        var paths = traversal.FindLookupPaths(request.ScanPath, request.ScanScope, request.ExcludeTests);

        if (paths == null)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(
                $"Choose an existing directory or .cs or .vb file. Received '{request.ScanPath}'.");
        }

        // Only lookups that compile C# need the project's implicit imports
        var implicitUsings = request.RequiresBinding && paths.Any(settings.UsesImplicitUsings);

        // Pass only source files to the reader
        var files = new DiscoverLookupFilesResult
        {
            Request = request,
            Paths = paths
                .Where(path => path.HasSourceFileExtension())
                .ToList(),
            ImplicitUsings = implicitUsings
        };

        return new Result<DiscoverLookupFilesResult>.Success(files);
    }
}
