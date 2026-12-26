using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCaseV2(SourceDecoder decoder)
    : IUseCase<DiscoverLookupFilesResult, ReadScopeResult>
{
    public Result<ReadScopeResult> Execute(DiscoverLookupFilesResult files)
    {
        var scope = new ReadScopeResult { Request = files.Request };
        var paths = files.Paths
            .Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path))
            .Order(StringComparer.Ordinal);

        foreach (var path in paths)
        {
            try
            {
                var source = ReadSource(path);

                if (source == null)
                {
                    var fullPath = Path.GetFullPath(path);

                    return Incomplete(scope, $"Unsupported encoding in '{fullPath}'.");
                }

                scope.Sources.Add(source);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return Incomplete(scope, $"{path}: {error.Message}");
            }
        }

        return new Result<ReadScopeResult>.Success(scope);
    }

    private SyntaxTree? ReadSource(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var text = decoder.DecodeIfSupported(bytes);

        if (text == null)
        {
            return null;
        }

        return path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase)
            ? VisualBasicSyntaxTree.ParseText(text, path: path)
            : CSharpSyntaxTree.ParseText(text, path: path);
    }

    private Result<ReadScopeResult> Incomplete(ReadScopeResult scope, string error)
    {
        if (scope.Sources.Count == 0)
        {
            return new Result<ReadScopeResult>.Failure($"Search incomplete. {error}");
        }

        // Search can report earlier matches, but cannot give a complete total
        var partial = new ReadScopeResult
        {
            Request = scope.Request,
            Sources = scope.Sources,
            ReadFailure = error
        };

        return new Result<ReadScopeResult>.Success(partial);
    }
}
