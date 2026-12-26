using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCase(LookupSourceFiles sourceFiles)
    : IUseCase<PrepareLookupResult, ReadScopeResult>
{
    public Result<ReadScopeResult> Execute(PrepareLookupResult files)
    {
        // Read the referenced library before the calling project
        var library = ReadSources(files.LibraryPaths, onlyCSharp: true);

        if (library.Error != null)
        {
            return new Result<ReadScopeResult>.Failure(library.Error);
        }

        // Definitions resolve C# identifiers while name searches include VB
        var sources = ReadSources(files.Paths, files.Request.IsDefinition);

        // Explicit projects require a complete library and caller before binding
        if (sources.Error != null && files.Request.Project != null)
        {
            return new Result<ReadScopeResult>.Failure(sources.Error);
        }

        // Search can still report matches from files read before the failure
        if (sources.Error != null && sources.Trees.Count == 0)
        {
            return new Result<ReadScopeResult>.Failure($"Search incomplete. {sources.Error}");
        }

        // Preserve any read failure alongside the available syntax trees
        var scope = CreateScope(files, sources, library.Trees);

        return new Result<ReadScopeResult>.Success(scope);
    }

    private ParsedSources ReadSources(List<string> files, bool onlyCSharp)
    {
        var sources = new ParsedSources();

        foreach (var parsed in sourceFiles.Read(files, onlyCSharp))
        {
            if (parsed is Result<SyntaxTree>.Failure failure)
            {
                sources.Error = failure.Error;

                return sources;
            }

            if (parsed is Result<SyntaxTree>.Success success)
            {
                sources.Trees.Add(success.Value);
            }
        }

        return sources;
    }

    private ReadScopeResult CreateScope(
        PrepareLookupResult files,
        ParsedSources sources,
        List<SyntaxTree> library)
    {
        return new ReadScopeResult
        {
            Request = files.Request,
            Sources = sources.Trees,
            Library = library,
            ImplicitUsings = files.ImplicitUsings,
            LibraryUsings = files.LibraryUsings,
            ReadFailure = sources.Error
        };
    }
}
