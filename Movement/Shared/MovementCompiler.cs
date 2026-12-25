using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Runtime.InteropServices;

namespace EditBear.Movement;

public class MovementCompiler(MovementFiles files, List<string> references)
{
    private List<MetadataReference>? metadata;

    public IEnumerable<string> Scan(string directory)
    {
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && new FileInfo(path).LinkTarget == null)
            {
                yield return path;
            }
        }

        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            var folder = new DirectoryInfo(child);
            if (folder.Name.ToLowerInvariant() is "bin" or "obj" or ".git" or ".vs" || folder.LinkTarget != null)
            {
                continue;
            }

            if (Directory.EnumerateFiles(child, "*.csproj").Any())
            {
                throw new IOException("Cannot scan nested projects.");
            }

            foreach (var path in Scan(child))
            {
                yield return path;
            }
        }
    }

    public SyntaxTree Read(string path)
    {
        var text = files.Read(path);
        return CSharpSyntaxTree.ParseText(text, path: path);
    }

    public CSharpCompilation Compile(string name, IEnumerable<SyntaxTree> trees, List<MetadataReference> dependencies)
    {
        metadata ??= Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")
            .Where(path => Path.GetFileName(path).StartsWith("System.") || Path.GetFileName(path) is "netstandard.dll" or "mscorlib.dll" or "Microsoft.CSharp.dll")
            .Where(path => !path.EndsWith(".Native.dll", StringComparison.OrdinalIgnoreCase))
            .Concat(references)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var all = metadata.Concat(dependencies);
        return CSharpCompilation.Create(name, trees, all, options);
    }

    public string? Check(CSharpCompilation compilation)
    {
        return compilation.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)?.ToString();
    }

    public string Newline(string text) => text.Contains("\r\n") ? "\r\n" : "\n";

    public string NamespaceOf(TypeDeclarationSyntax declaration)
    {
        var parts = declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(item => item.Name.ToString());
        return string.Join(".", parts);
    }
}

