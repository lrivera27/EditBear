using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class MovementGraph(MovementFiles files, MovementCompiler compiler)
{
    public List<MovementProject> Projects { get; } = [];

    public string? Load(List<string> paths)
    {
        foreach (var path in paths)
        {
            var failure = LoadProject(path);
            if (failure != null)
            {
                return failure;
            }
        }

        foreach (var project in Projects)
        {
            var failure = Connect(project);
            if (failure != null)
            {
                return failure;
            }
        }

        return Validate();
    }

    private string? LoadProject(string path)
    {
        if (!path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(path)
            || !File.Exists(path) || new FileInfo(path).LinkTarget != null)
        {
            return $"Missing or invalid project '{path}'.";
        }

        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full);
        var name = Path.GetFileNameWithoutExtension(path);
        if (directory == null || Projects.Any(project => project.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || project.DirectoryName.Equals(directory, StringComparison.OrdinalIgnoreCase)))
        {
            return "Found duplicate projects.";
        }

        for (var folder = new DirectoryInfo(directory); folder != null; folder = folder.Parent)
        {
            var props = Path.Combine(folder.FullName, "Directory.Build.props");
            var targets = Path.Combine(folder.FullName, "Directory.Build.targets");
            if (File.Exists(props) || File.Exists(targets) || folder.LinkTarget != null)
            {
                return "Cannot use inherited build settings or links.";
            }
        }

        var text = files.Read(full);
        var root = XElement.Parse(text, LoadOptions.PreserveWhitespace);
        if (!Supported(root))
        {
            return "Choose unconditional net10.0 projects with default items.";
        }

        var project = new MovementProject
        {
            Name = name,
            DirectoryName = directory,
            FileName = full,
            Original = text,
            Root = root
        };
        foreach (var file in compiler.Scan(directory))
        {
            var tree = compiler.Read(file);
            if (tree.GetRoot().DescendantTrivia().Any(item => item.GetStructure() is ConditionalDirectiveTriviaSyntax))
            {
                return "Cannot move types with conditional compilation.";
            }

            project.Trees.Add(file, tree);
        }

        Projects.Add(project);
        return null;
    }

    private bool Supported(XElement root)
    {
        if (root.Name != "Project" || root.Attributes().Count() != 1 || root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk"
            || root.Descendants("TargetFramework").Count() != 1 || root.Descendants("TargetFramework").First().Value != "net10.0")
        {
            return false;
        }

        foreach (var child in root.Elements())
        {
            if (child.HasAttributes || child.Name != "ItemGroup" && child.Name != "PropertyGroup")
            {
                return false;
            }

            var properties = child.Name == "PropertyGroup";
            foreach (var item in child.Elements())
            {
                var valid = properties
                    ? !item.HasAttributes && item.Name.LocalName is "TargetFramework" or "IsTestProject" or "Nullable" or "ImplicitUsings"
                    : item.Name == "ProjectReference" && item.Attributes().Count() == 1 && item.Attribute("Include") != null;
                if (!valid || item.HasElements)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private string? Connect(MovementProject project)
    {
        foreach (var element in project.Root.Descendants("ProjectReference"))
        {
            var include = element.Attribute("Include")?.Value.Replace('\\', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include))
            {
                return "Missing relative project reference.";
            }

            var full = Path.GetFullPath(include, project.DirectoryName);
            var dependency = Projects.Find(item => StringComparer.OrdinalIgnoreCase.Equals(item.FileName, full));
            if (dependency == null)
            {
                return $"Missing project '{include}'.";
            }

            if (!project.Edges.TryAdd(dependency, element))
            {
                return $"Found duplicate reference '{include}'.";
            }
        }

        return null;
    }

    public string? Validate()
    {
        var pending = Projects.ToList();
        var compiled = new Dictionary<MovementProject, HashSet<MovementProject>>();
        while (pending.Count != 0)
        {
            var next = pending.Find(project => project.Edges.Keys.All(compiled.ContainsKey));
            if (next == null)
            {
                return "Detected project reference cycle.";
            }

            var closure = next.Edges.Keys.Concat(next.Edges.Keys.SelectMany(item => compiled[item])).ToHashSet();
            compiled.Add(next, closure);
            pending.Remove(next);
        }

        foreach (var (project, closure) in compiled)
        {
            var dependencies = closure.Select(item => (MetadataReference)(item.Compilation ?? throw new IOException("Missing compilation.")).ToMetadataReference()).ToList();
            var trees = project.Trees.Values.ToList();
            var implicitUsings = project.Root.Descendants("ImplicitUsings").LastOrDefault()?.Value;
            if (implicitUsings is "true" or "enable")
            {
                var imports = CSharpSyntaxTree.ParseText("global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks;");
                trees.Add(imports);
            }

            project.Compilation = compiler.Compile(project.Name, trees, dependencies);
            var error = compiler.Check(project.Compilation);
            if (error != null)
            {
                return error;
            }
        }

        return null;
    }
}
