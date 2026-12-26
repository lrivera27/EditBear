using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Editing;

public class LocalBindings(List<SourceChange> changes, List<string> references, bool inMemoryScope)
{
    private readonly CompilationReferences metadata = new();
    private readonly Dictionary<string, CSharpCompilation> projects = new(SourcePaths.Comparer);

    public SemanticModel? Bind(EditSource source)
    {
        var project = ProjectScope.Find(source.Path);
        var directory = new FileInfo(project ?? source.Path).Directory;

        if (directory == null)
            return null;

        if (!projects.TryGetValue(directory.FullName, out var compilation))
            compilation = Compile(directory, project);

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

    private CSharpCompilation? Compile(DirectoryInfo directory, string? project)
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

        var resolved = metadata.Resolve(files, references);

        return CSharpCompilation.Create("Binding", trees, resolved, options);
    }
}
