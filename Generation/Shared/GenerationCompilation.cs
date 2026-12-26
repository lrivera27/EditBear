using System.Runtime.InteropServices;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Generation;

public class GenerationCompilation(SourceWriter writer, List<string> references)
{
    private const string Imports = "global using System;\nglobal using System.Collections.Generic;\nglobal using System.Linq;\nglobal using System.Threading.Tasks;\n";
    private const string WebImports = "global using Microsoft.Extensions.DependencyInjection;\nglobal using Microsoft.AspNetCore.Builder;\n";

    public CSharpCompilation Load(bool service, bool web, bool implicitUsings)
    {
        var trees = Sources(Environment.CurrentDirectory)
            .Select(ReadTree)
            .ToList();

        if (implicitUsings)
        {
            var imports = web ? Imports + WebImports : Imports;
            var globalTree = CSharpSyntaxTree.ParseText(imports);
            trees.Add(globalTree);
        }

        var paths = AssemblyPaths(service, web);
        var metadata = paths.Select(path => MetadataReference.CreateFromFile(path));
        var executable = service || trees.Any(HasTopLevelStatements);
        var kind = executable ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary;
        var options = new CSharpCompilationOptions(kind);

        return CSharpCompilation.Create("Generation", trees, metadata, options);
    }

    private IEnumerable<string> Sources(string root)
    {
        var directory = new DirectoryInfo(root);

        foreach (var file in directory.EnumerateFiles("*.cs"))
        {
            if (file.LinkTarget == null)
                yield return file.FullName;
        }

        foreach (var child in directory.EnumerateDirectories())
        {
            if (SkipDirectory(child))
                continue;

            foreach (var path in Sources(child.FullName))
            {
                yield return path;
            }
        }
    }

    private bool SkipDirectory(DirectoryInfo directory)
    {
        var excluded = directory.Name is "bin" or "obj" || directory.Name.StartsWith('.');

        if (excluded || directory.LinkTarget != null)
            return true;

        var marker = Path.Combine(directory.FullName, ".git");

        if (Path.Exists(marker))
            return true;

        return directory
            .EnumerateFiles("*.csproj")
            .Any();
    }

    private SyntaxTree ReadTree(string path)
    {
        var source = writer.Read(path);

        return CSharpSyntaxTree.ParseText(source, path: path);
    }

    private List<string> AssemblyPaths(bool service, bool web)
    {
        var runtimePath = RuntimeEnvironment.GetRuntimeDirectory();
        var runtime = new DirectoryInfo(runtimePath);
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty;
        var assemblies = trusted
            .Split(Path.PathSeparator)
            .Where(path => path.StartsWith(runtime.FullName, SourcePaths.Comparison))
            .ToList();
        assemblies.AddRange(references);

        if (!service || references.Count > 0)
            return assemblies;

        var shared = runtime.Parent?.Parent ?? throw new DirectoryNotFoundException();
        var framework = Path.Combine(shared.FullName, "Microsoft.AspNetCore.App", runtime.Name);
        var dependencies = Directory.GetFiles(framework, "Microsoft.Extensions.DependencyInjection*.dll");
        assemblies.AddRange(dependencies);

        if (!web)
            return assemblies;

        var webAssembly = Path.Combine(framework, "Microsoft.AspNetCore.dll");
        var hosting = Path.Combine(framework, "Microsoft.Extensions.Hosting.Abstractions.dll");
        assemblies.Add(webAssembly);
        assemblies.Add(hosting);

        return assemblies;
    }

    private bool HasTopLevelStatements(SyntaxTree tree)
    {
        var root = tree.GetCompilationUnitRoot();

        return root.Members.Any(member => member.IsKind(SyntaxKind.GlobalStatement));
    }
}
