using System.Xml;
using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class DiscoverLookupFilesUseCase(
    FileTraversal traversal,
    LookupSourceFiles sourceFiles,
    ProjectSettings settings,
    ProjectDiscovery projects) : IUseCase<LookupRequest, DiscoverLookupFilesResult>
{
    public Result<DiscoverLookupFilesResult> Execute(LookupRequest request)
    {
        var files = new DiscoverLookupFilesResult { Request = request };

        try
        {
            var error = request.Project == null
                ? DiscoverSources(files)
                : projects.Collect(files, request.Project);

            return error == null
                ? new Result<DiscoverLookupFilesResult>.Success(files)
                : new Result<DiscoverLookupFilesResult>.Failure(error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new Result<DiscoverLookupFilesResult>.Failure(exception.Message);
        }
    }

    private string? DiscoverSources(DiscoverLookupFilesResult files)
    {
        var request = files.Request;
        var root = request.ScanPath;

        if (File.Exists(root) && sourceFiles.IsSource(root))
        {
            files.Paths.Add(root);

            return null;
        }

        if (!Directory.Exists(root))
        {
            return $"Choose an existing directory or .cs or .vb file. Received '{root}'.";
        }

        var entries = traversal.Enumerate(request.ScanRoot, request.ScanScope, request.ExcludeTests);
        var paths = entries.Select(file => file.FullName);
        files.Paths.AddRange(paths);
        files.ImplicitUsings = request.RequiresBinding && files.Paths.Any(UsesImplicitUsings);

        return null;
    }

    private bool UsesImplicitUsings(string path)
    {
        if (!path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var root = XElement.Load(path);

        return settings.UsesImplicitUsings(root);
    }
}
