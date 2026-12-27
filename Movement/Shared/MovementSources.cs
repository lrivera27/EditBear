using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class MovementSources(SourceWriter writer)
{
    public IEnumerable<string> Scan(string directory)
    {
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                continue;

            if (new FileInfo(path).LinkTarget == null)
                yield return path;
        }

        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            var folder = new DirectoryInfo(child);
            var excluded = folder.Name.ToLowerInvariant() is "bin" or "obj" or ".git" or ".vs";

            if (excluded || folder.LinkTarget != null)
                continue;

            var projects = Directory.EnumerateFiles(child, "*.csproj");

            if (projects.Any())
                throw new IOException("Cannot scan nested projects.");

            foreach (var path in Scan(child))
            {
                yield return path;
            }
        }
    }

    public SyntaxTree Read(string path)
    {
        var text = writer.Read(path);

        return CSharpSyntaxTree.ParseText(text, path: path);
    }
}
