using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCaseV2(SourceDecoder decoder)
    : IUseCase<DiscoverLookupFilesResult, ReadScopeResult>
{
    public Result<ReadScopeResult> Execute(DiscoverLookupFilesResult files)
    {
        // Sort relative paths so the same file fails first on every run
        var paths = OrderSourcePaths(files.Paths);

        // Read and parse files until the first failure
        var scope = ReadSources(files, paths);

        // Search can still report matches from files read before the failure
        if (scope.ReadFailure != null && scope.Sources.Count == 0)
        {
            return new Result<ReadScopeResult>.Failure($"Search incomplete. {scope.ReadFailure}");
        }

        return new Result<ReadScopeResult>.Success(scope);
    }

    private IEnumerable<string> OrderSourcePaths(List<string> paths)
    {
        var root = Environment.CurrentDirectory;

        return paths
            .Select(path => Path.GetRelativePath(root, path))
            .Order(StringComparer.Ordinal);
    }

    private ReadScopeResult ReadSources(DiscoverLookupFilesResult files, IEnumerable<string> paths)
    {
        var scope = new ReadScopeResult { Request = files.Request, ImplicitUsings = files.ImplicitUsings };

        foreach (var path in paths)
        {
            byte[] bytes;

            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                scope.ReadFailure = $"{path}: {error.Message}";

                break;
            }

            var text = decoder.DecodeIfSupported(bytes);

            if (text == null)
            {
                var fullPath = Path.GetFullPath(path);
                scope.ReadFailure = $"Unsupported encoding in '{fullPath}'.";

                break;
            }

            var source = ParseSource(path, text);
            scope.Sources.Add(source);
        }

        return scope;
    }

    private SyntaxTree ParseSource(string path, string text)
    {
        var visualBasic = path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);

        return visualBasic
            ? VisualBasicSyntaxTree.ParseText(text, path: path)
            : CSharpSyntaxTree.ParseText(text, path: path);
    }
}
