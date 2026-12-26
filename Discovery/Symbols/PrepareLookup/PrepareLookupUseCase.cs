using System.Xml;

namespace EditBear.Discovery.Symbols;

public class PrepareLookupUseCase(ProjectSettings settings, ProjectDiscovery projects)
    : IUseCase<DiscoverFilesResult<LookupRequest>, PrepareLookupResult>
{
    public Result<PrepareLookupResult> Execute(DiscoverFilesResult<LookupRequest> input)
    {
        var request = input.Request;

        if (request.Project != null && !request.IsDefinition)
        {
            return new Result<PrepareLookupResult>.Failure("Only definition accepts an explicit project.");
        }

        try
        {
            // Resolve the calling project and its library without scanning the checkout
            if (request.Project != null)
            {
                return projects.Collect(request, request.Project);
            }

            // Collect source and project paths in a single pass
            var paths = SelectPaths(input.Files);

            // Only lookups that compile C# need the project's implicit imports
            var implicitUsings = request.RequiresBinding && paths.Any(settings.UsesImplicitUsings);

            // Pass only source files to the reader
            var sources = new PrepareLookupResult
            {
                Request = request,
                Paths = paths
                    .Where(path => path.HasSourceFileExtension())
                    .ToList(),
                ImplicitUsings = implicitUsings
            };

            return new Result<PrepareLookupResult>.Success(sources);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new Result<PrepareLookupResult>.Failure(error.Message);
        }
    }

    private List<string> SelectPaths(IEnumerable<FileInfo> files)
    {
        return files
            .Select(file => file.FullName)
            .Where(path => path.HasSourceFileExtension() || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
