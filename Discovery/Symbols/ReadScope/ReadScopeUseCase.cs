using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCase(SourceDecoder decoder, LookupSourceFiles sourceFiles)
    : IUseCase<DiscoverLookupFilesResult, ReadScopeResult>
{
    public Result<ReadScopeResult> Execute(DiscoverLookupFilesResult files)
    {
        var scope = new ReadScopeResult
        {
            Request = files.Request,
            ImplicitUsings = files.ImplicitUsings,
            LibraryUsings = files.LibraryUsings
        };

        // Explicit projects require a complete library and caller before binding
        if (files.Request.Project != null)
        {
            var error = Parse(files.LibraryPaths, scope.Library, true) ?? Parse(files.Paths, scope.Sources, true);

            return error == null
                ? new Result<ReadScopeResult>.Success(scope)
                : new Result<ReadScopeResult>.Failure(error);
        }

        // A loose search can still report matches preceding a read failure
        scope.ReadFailure = Parse(files.Paths, scope.Sources, files.Request.IsDefinition);

        return new Result<ReadScopeResult>.Success(scope);
    }

    private string? Parse(List<string> paths, List<SyntaxTree> trees, bool onlyCSharp)
    {
        var files = paths.Where(sourceFiles.IsSource)
            .Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path))
            .Order(StringComparer.Ordinal);

        foreach (var file in files)
        {
            var vb = file.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);

            if (vb && onlyCSharp)
            {
                continue;
            }

            try
            {
                var bytes = File.ReadAllBytes(file);
                var text = decoder.DecodeIfSupported(bytes);

                if (text == null)
                {
                    var fullPath = Path.GetFullPath(file);

                    return $"Unsupported encoding in '{fullPath}'.";
                }

                var tree = vb
                    ? VisualBasicSyntaxTree.ParseText(text, path: file)
                    : CSharpSyntaxTree.ParseText(text, path: file);
                trees.Add(tree);
            }
            catch (DecoderFallbackException)
            {
                return $"Unsupported encoding: {file}";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return $"{file}: {exception.Message}";
            }
        }

        return null;
    }
}
