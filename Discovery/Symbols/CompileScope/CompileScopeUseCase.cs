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
        var framework = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
            .Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path).StartsWith("System.") || Path.GetFileName(path) is "netstandard.dll" or "mscorlib.dll" or "Microsoft.CSharp.dll");
        var metadata = new List<MetadataReference>();
        foreach (var file in framework.Concat(references).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var reference = MetadataReference.CreateFromFile(file);
                metadata.Add(reference);
            }
            catch (Exception exception) when (exception is ArgumentException or BadImageFormatException or IOException or UnauthorizedAccessException)
            {
                return new Result<CompileScopeResult>.Failure($"Cannot read --reference {file}: {exception.Message}");
            }
        }

        if (scope.Library.Count > 0)
        {
            var library = Build("Library", scope.Library, metadata, scope.LibraryUsings);
            var failure = Validate(library);
            if (failure != null)
            {
                return new Result<CompileScopeResult>.Failure(failure);
            }

            var reference = library.ToMetadataReference();
            metadata.Add(reference);
        }

        var compilation = Build("Caller", scope.Sources, metadata, scope.ImplicitUsings);
        var error = scope.Library.Count > 0 ? Validate(compilation) : null;

        if (error != null)
        {
            return new Result<CompileScopeResult>.Failure(error);
        }

        var result = new CompileScopeResult
        {
            Request = scope.Request,
            Sources = scope.Sources,
            Library = scope.Library,
            ReadFailure = scope.ReadFailure,
            Compilation = compilation
        };

        return new Result<CompileScopeResult>.Success(result);
    }

    private CSharpCompilation Build(
        string name,
        List<SyntaxTree> sources,
        List<MetadataReference> metadata,
        bool implicitUsings)
    {
        var files = sources.OfType<CSharpSyntaxTree>().Cast<SyntaxTree>().ToList();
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
        var diagnostic = compilation.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error || d.Id == "CS0436");
        return diagnostic?.ToString();
    }
}
