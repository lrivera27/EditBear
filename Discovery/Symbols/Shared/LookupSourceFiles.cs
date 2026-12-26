using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class LookupSourceFiles(SourceDecoder decoder)
{
    public bool IsSource(string path)
    {
        var extension = Path.GetExtension(path);

        return extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
    }

    public IEnumerable<Result<SyntaxTree>> Read(List<string> paths, bool onlyCSharp)
    {
        var files = paths.Where(IsSource)
            .Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path))
            .Order(StringComparer.Ordinal);

        foreach (var file in files)
        {
            var vb = file.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);

            if (vb && onlyCSharp)
            {
                continue;
            }

            var result = Parse(file, vb);

            yield return result;

            if (result is Result<SyntaxTree>.Failure)
            {
                yield break;
            }
        }
    }

    private Result<SyntaxTree> Parse(string file, bool vb)
    {
        try
        {
            var bytes = File.ReadAllBytes(file);
            var text = decoder.DecodeIfSupported(bytes);

            if (text == null)
            {
                var fullPath = Path.GetFullPath(file);

                return new Result<SyntaxTree>.Failure($"Unsupported encoding in '{fullPath}'.");
            }

            var tree = vb
                ? VisualBasicSyntaxTree.ParseText(text, path: file)
                : CSharpSyntaxTree.ParseText(text, path: file);

            return new Result<SyntaxTree>.Success(tree);
        }
        catch (DecoderFallbackException)
        {
            return new Result<SyntaxTree>.Failure($"Unsupported encoding: {file}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<SyntaxTree>.Failure($"{file}: {exception.Message}");
        }
    }
}
