using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Discovery.Symbols;

public class CompileScopeUseCase(List<string> references) : IUseCase<ReadScopeResult, CompileScopeResult>
{
    private const string Imports = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    public Result<CompileScopeResult> Execute(ReadScopeResult scope)
    {
        var metadata = new List<MetadataReference>();

        // Load framework assemblies and explicit references
        var referenceError = LoadReferences(metadata);

        if (referenceError != null)
        {
            return new Result<CompileScopeResult>.Failure(referenceError);
        }

        // Compile the referenced project if one was supplied
        var libraryError = AddLibrary(scope, metadata);

        if (libraryError != null)
        {
            return new Result<CompileScopeResult>.Failure(libraryError);
        }

        // Compile the caller with its own implicit imports
        var compilation = Build("Caller", scope.Sources, metadata, scope.ImplicitUsings);

        // Require a clean caller compilation only when binding against a library
        var error = scope.Library.Count > 0 ? Validate(compilation) : null;

        if (error != null)
        {
            return new Result<CompileScopeResult>.Failure(error);
        }

        // Carry partial reads forward for the search to report
        var result = CreateScope(scope, compilation);

        return new Result<CompileScopeResult>.Success(result);
    }

    private string? LoadReferences(List<MetadataReference> metadata)
    {
        var framework = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
            .Split(Path.PathSeparator)
            .Where(path =>
            {
                var fileName = Path.GetFileName(path);

                return fileName.StartsWith("System.") || fileName is "netstandard.dll" or "mscorlib.dll" or "Microsoft.CSharp.dll";
            });

        var referencePaths = framework
            .Concat(references)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var file in referencePaths)
        {
            try
            {
                var reference = MetadataReference.CreateFromFile(file);
                metadata.Add(reference);
            }
            catch (Exception exception) when (exception is ArgumentException or BadImageFormatException or IOException or UnauthorizedAccessException)
            {
                return $"Cannot read --reference {file}: {exception.Message}";
            }
        }

        return null;
    }

    private string? AddLibrary(ReadScopeResult scope, List<MetadataReference> metadata)
    {
        if (scope.Library.Count == 0)
        {
            return null;
        }

        var library = Build("Library", scope.Library, metadata, scope.LibraryUsings);
        var failure = Validate(library);

        if (failure != null)
        {
            return failure;
        }

        var reference = library.ToMetadataReference();
        metadata.Add(reference);

        return null;
    }

    private CSharpCompilation Build(
        string name,
        List<SyntaxTree> sources,
        List<MetadataReference> metadata,
        bool implicitUsings)
    {
        var files = sources
            .Where(source => source is CSharpSyntaxTree)
            .ToList();

        if (implicitUsings)
        {
            var imports = CSharpSyntaxTree.ParseText(Imports);
            files.Add(imports);
        }

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);

        return CSharpCompilation.Create(name, files, metadata, options);
    }

    private string? Validate(CSharpCompilation compilation)
    {
        var diagnostic = compilation
            .GetDiagnostics()
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error || d.Id == "CS0436");

        return diagnostic?.ToString();
    }

    private CompileScopeResult CreateScope(ReadScopeResult scope, CSharpCompilation compilation)
    {
        return new CompileScopeResult
        {
            Request = scope.Request,
            Sources = scope.Sources,
            Library = scope.Library,
            ReadFailure = scope.ReadFailure,
            Compilation = compilation
        };
    }
}
