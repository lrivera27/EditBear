using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCase(LookupSourceFiles sourceFiles)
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
        foreach (var result in sourceFiles.Read(paths, onlyCSharp))
        {
            if (result is not Result<SyntaxTree>.Success { Value: var tree })
            {
                return ((Result<SyntaxTree>.Failure)result).Error;
            }

            trees.Add(tree);
        }

        return null;
    }
}
