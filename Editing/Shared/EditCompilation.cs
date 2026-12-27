using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Editing;

public class EditCompilation
{
    private readonly Dictionary<string, MetadataReference> cache = new(SourcePaths.Comparer);

    private readonly Dictionary<string, CSharpCompilation> projects = new(SourcePaths.Comparer);

    public SemanticModel? Bind(
        EditSource source,
        List<SourceChange> changes,
        List<string> references,
        bool inMemoryScope)
    {
        var project = ProjectScope.Find(source.Path);
        var directory = new FileInfo(project ?? source.Path).Directory;

        if (directory == null)
            return null;

        if (!projects.TryGetValue(directory.FullName, out var compilation))
            compilation = Compile(directory, project, changes, references, inMemoryScope);

        if (compilation == null)
            return null;

        var paths = changes.ToDictionary(c => Path.GetFullPath(c.Path), SourcePaths.Comparer);
        var current = Path.GetFullPath(source.Path);

        foreach (var tree in compilation.SyntaxTrees)
        {
            if (tree.FilePath.Equals(current, SourcePaths.Comparison))
            {
                compilation = compilation.ReplaceSyntaxTree(tree, source.Root.SyntaxTree);

                continue;
            }

            if (paths.TryGetValue(tree.FilePath, out var edited) && tree
                .GetText()
                .ToString() != edited.Text)
            {
                var updated = CSharpSyntaxTree.ParseText(edited.Text, path: tree.FilePath);
                compilation = compilation.ReplaceSyntaxTree(tree, updated);
            }
        }

        projects[directory.FullName] = compilation;

        return compilation.ContainsSyntaxTree(source.Root.SyntaxTree) ? compilation.GetSemanticModel(source.Root.SyntaxTree) : null;
    }

    private CSharpCompilation? Compile(
        DirectoryInfo directory,
        string? project,
        List<SourceChange> changes,
        List<string> references,
        bool inMemoryScope)
    {
        // A refactor step already has the complete source set, including new files awaiting their first write
        var files = inMemoryScope ? changes : new ProjectFiles().ReadFiles(directory, changes);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var trees = files
            .Select(file =>
            {
                var path = Path.GetFullPath(file.Path);

                return CSharpSyntaxTree.ParseText(file.Text, path: path);
            })
            .ToList();
        var conditional = trees.Any(tree => tree
            .GetRoot()
            .DescendantTrivia()
            .Any(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia)));

        if (conditional)
            return null;

        var settings = project == null ? "" : File.ReadAllText(project);

        if (settings.Contains("<ImplicitUsings>enable"))
        {
            var imports = CSharpSyntaxTree.ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks;");
            trees.Add(imports);
        }

        var resolved = Resolve(files, references);

        return CSharpCompilation.Create("Binding", trees, resolved, options);
    }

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
