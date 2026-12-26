using EditBear.Writing;
using Microsoft.CodeAnalysis;

namespace EditBear.Editing;

public class CompilationReferences
{
    private readonly Dictionary<string, MetadataReference> cache = new(SourcePaths.Comparer);

    public List<MetadataReference> Resolve(List<SourceChange> files, List<string> libraries, string? framework = null)
    {
        var runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? throw new IOException("Missing runtime assemblies.");
        var paths = trusted
            .Split(Path.PathSeparator)
            .Where(p => p.StartsWith(runtime, SourcePaths.Comparison))
            .ToList();

        if (framework == "net8.0")
            paths = NetEight(runtime);

        if (files.Any(f => f.Original?.Contains("using Microsoft.CodeAnalysis") == true))
        {
            paths.Add(typeof(SyntaxTree).Assembly.Location);
            paths.Add(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location);
            paths.Add(typeof(Microsoft.CodeAnalysis.VisualBasic.VisualBasicCompilation).Assembly.Location);
        }

        var libraryPaths = libraries.Select(Path.GetFullPath);
        paths.AddRange(libraryPaths);
        var result = new List<MetadataReference>();

        foreach (var path in paths.Distinct(SourcePaths.Comparer))
        {
            if (!cache.TryGetValue(path, out var reference))
            {
                reference = MetadataReference.CreateFromFile(path);
                cache[path] = reference;
            }

            result.Add(reference);
        }

        return result;
    }

    private List<string> NetEight(string runtime)
    {
        var directory = new DirectoryInfo(runtime).Parent?.Parent?.Parent ?? throw new IOException("Cannot locate SDK.");
        var packs = Path.Combine(directory.FullName, "packs", "Microsoft.NETCore.App.Ref");
        var versions = Directory.GetDirectories(packs, "8.0.*");

        if (versions.Length != 1)
            throw new IOException("Expected one .NET 8 targeting pack.");

        var folder = Path.Combine(versions[0], "ref", "net8.0");

        return Directory
            .GetFiles(folder, "*.dll")
            .ToList();
    }
}
