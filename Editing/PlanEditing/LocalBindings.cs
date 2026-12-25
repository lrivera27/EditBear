using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Editing;

public class LocalBindings(List<SourceChange> changes, List<string> references)
{
    private readonly CompilationReferences metadata = new();
    private readonly Dictionary<string, CSharpCompilation> projects = new(StringComparer.OrdinalIgnoreCase);

    public SemanticModel? Bind(EditSource source)
    {
        var project = ProjectScope.Find(source.Path);
        var directory = new FileInfo(project ?? source.Path).Directory;
        if (directory == null)
        {
            return null;
        }

        if (!projects.TryGetValue(directory.FullName, out var compilation))
        {
            var files = new ProjectFiles().ReadFiles(directory, changes);
            var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
            var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Text, path: Path.GetFullPath(f.Path))).ToList();
            if (trees.Any(t => t.GetRoot().DescendantTrivia().Any(c => c.IsKind(SyntaxKind.IfDirectiveTrivia))))
            {
                return null;
            }

            if (project != null && File.ReadAllText(project).Contains("<ImplicitUsings>enable"))
            {
                trees.Add(CSharpSyntaxTree.ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks;"));
            }

            var resolved = metadata.Resolve(files, references);
            compilation = CSharpCompilation.Create("Binding", trees, resolved, options);
        }

        var paths = changes.ToDictionary(c => Path.GetFullPath(c.Path), StringComparer.OrdinalIgnoreCase);
        var current = Path.GetFullPath(source.Path);
        foreach (var tree in compilation.SyntaxTrees)
        {
            if (tree.FilePath.Equals(current, StringComparison.OrdinalIgnoreCase))
            {
                compilation = compilation.ReplaceSyntaxTree(tree, source.Root.SyntaxTree);
                continue;
            }

            if (paths.TryGetValue(tree.FilePath, out var edited) && tree.GetText().ToString() != edited.Text)
            {
                var updated = CSharpSyntaxTree.ParseText(edited.Text, path: tree.FilePath);
                compilation = compilation.ReplaceSyntaxTree(tree, updated);
            }
        }

        projects[directory.FullName] = compilation;
        return compilation.ContainsSyntaxTree(source.Root.SyntaxTree) ? compilation.GetSemanticModel(source.Root.SyntaxTree) : null;
    }
}
