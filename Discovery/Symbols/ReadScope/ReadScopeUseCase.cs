using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCase(LookupSourceFiles sourceFiles)
    : IUseCase<PrepareLookupResult, ReadScopeResult>
{
    public Result<ReadScopeResult> Execute(PrepareLookupResult files)
    {
        // Read the entire referenced library before binding any caller files
        var library = ReadLibrary(files.LibraryPaths);

        if (library is not Result<List<SyntaxTree>>.Success { Value: var trees })
            return library.PropagateFailure<ReadScopeResult>();

        // Keep a partial scope only when earlier files can still produce search hits
        return ReadCaller(files, trees);
    }

    private Result<List<SyntaxTree>> ReadLibrary(List<string> paths)
    {
        var trees = new List<SyntaxTree>();

        foreach (var parsed in sourceFiles.Read(paths, onlyCSharp: true))
        {
            if (parsed is not Result<SyntaxTree>.Success { Value: var tree })
                return parsed.PropagateFailure<List<SyntaxTree>>();

            trees.Add(tree);
        }

        return new Result<List<SyntaxTree>>.Success(trees);
    }

    private Result<ReadScopeResult> ReadCaller(PrepareLookupResult files, List<SyntaxTree> library)
    {
        var scope = new ReadScopeResult
        {
            Request = files.Request,
            Library = library,
            ImplicitUsings = files.ImplicitUsings,
            LibraryUsings = files.LibraryUsings
        };

        foreach (var parsed in sourceFiles.Read(files.Paths, files.Request.IsDefinition))
        {
            if (parsed is Result<SyntaxTree>.Success success)
            {
                scope.Sources.Add(success.Value);

                continue;
            }

            var failure = parsed.PropagateFailure<ReadScopeResult>();

            if (files.Request.Project != null)
                return failure;

            if (scope.Sources.Count == 0)
                return new Result<ReadScopeResult>.Failure($"Search incomplete. {failure.Error}");

            scope.ReadFailure = failure.Error;

            break;
        }

        return new Result<ReadScopeResult>.Success(scope);
    }
}
