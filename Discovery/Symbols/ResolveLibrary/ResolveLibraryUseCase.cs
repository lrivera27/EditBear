using System.Xml;
using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class ResolveLibraryUseCase(LocalProjectFiles projectFiles, ProjectSettings settings)
    : IUseCase<ResolveLibraryRequest, PrepareLookupResult>
{
    public Result<PrepareLookupResult> Execute(ResolveLibraryRequest request)
    {
        var caller = request.Caller;
        var library = caller.LibraryPath;

        try
        {
            // Reject inherited settings, links and nested projects in the library
            var dependency = projectFiles.Collect(library);

            if (dependency is not Result<List<string>>.Success { Value: var libraryFiles })
                return dependency.PropagateFailure<PrepareLookupResult>();

            // Require a standalone library with C# sources
            var libraryRoot = XElement.Load(library);

            if (!settings.IsSupported(libraryRoot))
                return new Result<PrepareLookupResult>.Failure("Expected plain net10.0 Microsoft.NET.Sdk settings.");

            var hasReferences = libraryRoot
                .Elements("ItemGroup")
                .Elements()
                .Any();

            if (hasReferences)
                return new Result<PrepareLookupResult>.Failure("Library cannot have further references.");

            if (!libraryFiles.Any(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
                return new Result<PrepareLookupResult>.Failure("Expected C# source in the direct ProjectReference.");

            // Keep the sources and implicit imports separate for each compilation
            var files = new PrepareLookupResult
            {
                Request = request.Lookup,
                Paths = caller.Paths,
                ImplicitUsings = caller.ImplicitUsings,
                LibraryPaths = libraryFiles,
                LibraryUsings = libraryRoot.UsesImplicitUsings()
            };

            return new Result<PrepareLookupResult>.Success(files);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new Result<PrepareLookupResult>.Failure(error.Message);
        }
    }
}
