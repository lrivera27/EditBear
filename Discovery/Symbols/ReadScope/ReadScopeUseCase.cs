using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCase(SourceDecoder decoder)
    : IUseCase<DiscoverLookupFilesResult, ReadScopeResult>
{
    public Result<ReadScopeResult> Execute(DiscoverLookupFilesResult files)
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

        if (files.Count == 0)
        {
            return sources;
        }

        // Sort relative paths so the same file fails first on every run
        var paths = OrderSourcePaths(files, onlyCSharp);

        foreach (var path in paths)
        {
            sources.Error = ReadAndAddSource(path, sources.Trees);

            if (sources.Error != null)
            {
                break;
            }
        }

        return sources;
    }

    private IEnumerable<string> OrderSourcePaths(List<string> files, bool onlyCSharp)
    {
        var root = Environment.CurrentDirectory;

        return files
            .Where(path => onlyCSharp ? path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) : path.HasSourceFileExtension())
            .Select(path => Path.GetRelativePath(root, path))
            .Order(StringComparer.Ordinal);
    }

    private string? ReadAndAddSource(string path, List<SyntaxTree> trees)
    {
        byte[] bytes;

        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"{path}: {error.Message}";
        }

        var text = decoder.DecodeIfSupported(bytes);

        if (text == null)
        {
            var fullPath = Path.GetFullPath(path);

            return $"Unsupported encoding in '{fullPath}'.";
        }

        var source = ParseSource(path, text);
        trees.Add(source);

        return null;
    }

    private SyntaxTree ParseSource(string path, string text)
    {
        var visualBasic = path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);

        return visualBasic
            ? VisualBasicSyntaxTree.ParseText(text, path: path)
            : CSharpSyntaxTree.ParseText(text, path: path);
    }

    private ReadScopeResult CreateScope(
        DiscoverLookupFilesResult files,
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
