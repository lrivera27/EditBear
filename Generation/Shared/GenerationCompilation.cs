using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Runtime.InteropServices;

namespace EditBear.Generation;

public class GenerationCompilation(SourceWriter writer, List<string> references)
{
    public CSharpCompilation Load(bool service, bool web, bool implicitUsings)
    {
        var trees = Sources(Environment.CurrentDirectory).Select(ReadTree).ToList();
        if (implicitUsings)
        {
            var imports = "global using System;\nglobal using System.Collections.Generic;\nglobal using System.Linq;\nglobal using System.Threading.Tasks;\n";
            var webImports = web ? "global using Microsoft.Extensions.DependencyInjection;\nglobal using Microsoft.AspNetCore.Builder;\n" : "";
            var globalTree = CSharpSyntaxTree.ParseText(imports + webImports);
            trees.Add(globalTree);
        }

        var runtime = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory());
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? "";
        var assemblies = trusted.Split(Path.PathSeparator)
            .Where(path => path.StartsWith(runtime.FullName, StringComparison.OrdinalIgnoreCase)).ToList();
        assemblies.AddRange(references);
        if (service && references.Count == 0)
        {
            var shared = runtime.Parent?.Parent ?? throw new DirectoryNotFoundException();
            var framework = Path.Combine(shared.FullName, "Microsoft.AspNetCore.App", runtime.Name);
            assemblies.AddRange(Directory.GetFiles(framework, "Microsoft.Extensions.DependencyInjection*.dll"));
            if (web)
            {
                assemblies.Add(Path.Combine(framework, "Microsoft.AspNetCore.dll"));
                assemblies.Add(Path.Combine(framework, "Microsoft.Extensions.Hosting.Abstractions.dll"));
            }
        }

        var metadata = assemblies.Select(path => MetadataReference.CreateFromFile(path));
        var executable = service || trees.Any(x => x.GetCompilationUnitRoot().Members.Any(m => m.IsKind(SyntaxKind.GlobalStatement)));
        var kind = executable ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary;
        var options = new CSharpCompilationOptions(kind);
        return CSharpCompilation.Create("Generation", trees, metadata, options);
    }

    public string? Check(CSharpCompilation compilation, GenerationPlan plan)
    {
        foreach (var change in plan.Changes)
        {
            var path = Path.GetFullPath(change.Path);
            var original = compilation.SyntaxTrees.FirstOrDefault(x => string.Equals(x.FilePath, path, StringComparison.OrdinalIgnoreCase));
            var replacement = CSharpSyntaxTree.ParseText(change.Text, path: path);
            compilation = original == null ? compilation.AddSyntaxTrees(replacement) : compilation.ReplaceSyntaxTree(original, replacement);
        }

        var error = compilation.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        return error?.ToString();
    }

    private SyntaxTree ReadTree(string path)
    {
        var source = writer.Read(path);
        return CSharpSyntaxTree.ParseText(source, path: path);
    }

    private IEnumerable<string> Sources(string root)
    {
        var directory = new DirectoryInfo(root);
        foreach (var file in directory.EnumerateFiles("*.cs"))
        {
            if (file.LinkTarget == null)
            {
                yield return file.FullName;
            }
        }

        foreach (var child in directory.EnumerateDirectories())
        {
            if (child.Name is "bin" or "obj" || child.Name.StartsWith('.') || child.LinkTarget != null
                || Path.Exists(Path.Combine(child.FullName, ".git")) || child.EnumerateFiles("*.csproj").Any())
            {
                continue;
            }

            foreach (var path in Sources(child.FullName))
            {
                yield return path;
            }
        }
    }
}
