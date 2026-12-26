using System.Xml;
using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class ResolveCallerUseCase(LocalProjectFiles files, ProjectSettings settings)
    : IUseCase<LookupRequest, ResolveCallerResult>
{
    public Result<ResolveCallerResult> Execute(LookupRequest request)
    {
        if (!request.IsDefinition || request.Project == null)
            return new Result<ResolveCallerResult>.Failure("Expected a definition with a calling project.");

        try
        {
            // Restrict both input paths to local files without links
            var caller = files.Resolve(".", request.Project);
            var source = files.Resolve(".", request.Path);

            if (caller == null || source == null)
                return new Result<ResolveCallerResult>.Failure("Expected a local calling project and source file without links.");

            // Check the caller before following its one unconditional reference
            var app = files.Collect(caller);

            if (app is not Result<List<string>>.Success { Value: var callerFiles })
                return app.PropagateFailure<ResolveCallerResult>();

            // Only plain SDK projects have predictable compile inputs
            var appRoot = XElement.Load(caller);

            if (!settings.IsSupported(appRoot))
                return new Result<ResolveCallerResult>.Failure("Expected plain net10.0 Microsoft.NET.Sdk settings.");

            // Only one unconditional reference can identify the target library
            var reference = DirectReference(appRoot);

            if (reference == null)
                return new Result<ResolveCallerResult>.Failure("Expected one unconditional ProjectReference.");

            if (!callerFiles.Contains(source, SourcePaths.Comparer))
                return new Result<ResolveCallerResult>.Failure("File must be in the calling project.");

            // Follow the reference relative to the calling project
            var folder = Path.GetDirectoryName(caller) ?? ".";
            var library = files.Resolve(folder, reference);

            if (library == null)
                return new Result<ResolveCallerResult>.Failure("Expected a local ProjectReference without links.");

            var result = new ResolveCallerResult
            {
                Paths = callerFiles,
                ImplicitUsings = appRoot.UsesImplicitUsings(),
                LibraryPath = library
            };

            return new Result<ResolveCallerResult>.Success(result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new Result<ResolveCallerResult>.Failure(error.Message);
        }
    }

    private string? DirectReference(XElement project)
    {
        var groups = project
            .Elements("ItemGroup")
            .ToList();

        if (groups.Any(group => group.HasAttributes))
            return null;

        var items = groups
            .Elements()
            .ToList();

        if (items is not [var reference])
            return null;

        if (reference.Name != "ProjectReference" || reference.HasElements)
            return null;

        var attributes = reference
            .Attributes()
            .Count();

        return attributes == 1 ? reference.Attribute("Include")?.Value : null;
    }
}
