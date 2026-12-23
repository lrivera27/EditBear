using System.Text.Json;
using System.Xml.Linq;
using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.EditSource;

internal class RestoredProject(
    FileInfo project,
    XElement settings,
    JsonElement assets,
    RestoredFramework framework,
    SourceCompilation sources)
{
    private readonly Dictionary<string, JsonProperty> _targets = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<MetadataReference> _references = [];

    internal RefactorProject? Load()
    {
        var description = assets.GetProperty("project");
        var restore = description.GetProperty("restore");
        if (!MatchesProject(restore) || !IndexTargets())
        {
            return null;
        }

        var declarations = settings.Elements("ItemGroup").ToList();
        if (declarations.Any(group => group.HasAttributes))
        {
            return null;
        }

        var items = declarations.SelectMany(group => group.Elements()).ToList();
        var packages = items.Where(item => item.Name == "PackageReference").ToList();
        var siblings = items.Where(item => item.Name == "ProjectReference").ToList();
        var imports = items.Where(item => item.Name == "Using").ToList();
        if (items.Count != packages.Count + siblings.Count + imports.Count || !AddSiblings(restore, siblings))
        {
            return null;
        }

        var dependencies = description.GetProperty("frameworks").GetProperty(framework.Name);
        if (!AddPackages(restore, dependencies, packages) || _references.Count == 0 && !framework.UsesTargetingPack)
        {
            return null;
        }

        return Compile(imports);
    }

    private RefactorProject? Compile(List<XElement> imports)
    {
        var source = DirectReferenceProject.Prepare(project, settings, sources, allowCheckoutRoot: true);
        if (source.Compilation == null || project.DirectoryName is not { } root)
        {
            return null;
        }

        var target = framework.Bind(source.Compilation);
        var compilation = target.AddReferences(_references);
        if (_references.Any(reference => compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol))
        {
            return null;
        }

        // SDK test templates supply namespaces through <Using Include="..."/> in the project
        var directives = new List<string>();
        foreach (var import in imports)
        {
            if (import.HasElements || import.Attributes().ToList() is not [var include] || include.Name != "Include"
                || !include.Value.Split('.').All(SyntaxFacts.IsValidIdentifier))
            {
                return null;
            }

            directives.Add($"global using global::{include.Value};");
        }

        if (directives.Count > 0)
        {
            var text = string.Join("\n", directives);
            var tree = CSharpSyntaxTree.ParseText(text);
            compilation = compilation.AddSyntaxTrees(tree);
        }

        return new RefactorProject(compilation, root, source.Incomplete, source.VisualBasicFiles);
    }

    private bool MatchesProject(JsonElement restore)
    {
        var name = Path.GetFileNameWithoutExtension(project.Name);
        // SDK 10.0.1xx and 10.0.4xx emit different formats for the same single-target restore
        return assets.GetProperty("version").GetInt32() is 3 or 4
            && restore.GetProperty("projectStyle").GetString() == "PackageReference"
            && restore.GetProperty("projectName").GetString() == name
            && restore.GetProperty("projectPath").GetString() == project.FullName
            && restore.GetProperty("projectUniqueName").GetString() == project.FullName
            && restore.GetProperty("originalTargetFrameworks").EnumerateArray().ToList() is [var target]
            && target.GetString() == framework.Name;
    }

    private bool IndexTargets()
    {
        var groups = assets.GetProperty("targets").EnumerateObject().ToList();
        if (groups is not [var group] || group.Name != framework.Name)
        {
            return false;
        }

        foreach (var target in group.Value.EnumerateObject())
        {
            if (target.Name.Split('/') is not [var name, var version] || !LocalReference.IsName(name)
                || !LocalReference.IsName(version) || !_targets.TryAdd(name, target))
            {
                return false;
            }
        }

        return _targets.Count == assets.GetProperty("libraries").EnumerateObject().Count();
    }

    private bool AddSiblings(JsonElement restore, List<XElement> siblings)
    {
        var resolved = restore.GetProperty("frameworks").GetProperty(framework.Name).GetProperty("projectReferences");
        if (resolved.EnumerateObject().Count() != siblings.Count || project.Directory is not { } directory)
        {
            return false;
        }

        var boundary = ProjectBoundary(directory);
        foreach (var item in siblings)
        {
            if (item.HasElements || item.Attributes().ToList() is not [{ Name.LocalName: "Include" } include])
            {
                return false;
            }

            var file = DirectReferenceProject.LocalProject(include.Value, directory.FullName, boundary);
            if (file == null || file.DirectoryName == directory.FullName
                || resolved.GetProperty(file.FullName).GetProperty("projectPath").GetString() != file.FullName
                || !AddSibling(directory, file))
            {
                return false;
            }
        }

        return true;
    }

    private static string ProjectBoundary(DirectoryInfo directory)
    {
        var boundary = directory.FullName;
        for (var folder = directory; folder != null; folder = folder.Parent)
        {
            if (SourceFiles.IsCheckoutRoot(folder))
            {
                return folder.FullName;
            }

            if (folder.FullName == Environment.CurrentDirectory)
            {
                boundary = folder.FullName;
            }
        }

        return boundary;
    }

    private bool AddSibling(DirectoryInfo directory, FileInfo file)
    {
        var name = Path.GetFileNameWithoutExtension(file.Name);
        if (!_targets.Remove(name, out var target) || target.Value.GetProperty("type").GetString() != "project")
        {
            return false;
        }

        var library = assets.GetProperty("libraries").GetProperty(target.Name);
        var path = Path.GetRelativePath(directory.FullName, file.FullName).Replace('\\', '/');
        if (library.GetProperty("type").GetString() != "project" || library.GetProperty("path").GetString() != path
            || library.GetProperty("msbuildProject").GetString() != path
            || !target.Value.GetProperty("compile").TryGetProperty($"bin/placeholder/{name}.dll", out _))
        {
            return false;
        }

        // A sibling can be unbuilt or have stale outputs. Preserve its assembly boundary in memory
        var xml = DirectReferenceProject.Read(file, restored: true);
        if (xml == null || xml.Elements("ItemGroup").Any()
            || xml.Elements("PropertyGroup").Elements("TargetFramework").Single().Value.Trim() != framework.Name)
        {
            return false;
        }

        var load = DirectReferenceProject.Prepare(file, xml, sources);
        if (load.Compilation == null)
        {
            return false;
        }

        var compilation = framework.Bind(load.Compilation);
        if (compilation.GetDiagnostics().Any(item => item.Severity == DiagnosticSeverity.Error))
        {
            return false;
        }

        var reference = compilation.ToMetadataReference();
        _references.Add(reference);
        return true;
    }

    private bool AddPackages(JsonElement restore, JsonElement target, List<XElement> packages)
    {
        if (!target.TryGetProperty("dependencies", out var declarations))
        {
            return packages.Count == 0 && _targets.Count == 0;
        }

        var cache = RestoredPackages.Open(assets, restore, framework);
        if (cache == null || declarations.EnumerateObject().Count() != packages.Count)
        {
            return false;
        }

        var queue = new Queue<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in packages)
        {
            var id = (string?)item.Attribute("Include");
            if (id == null || !seen.Add(id) || !MatchesPackage(item, id, declarations))
            {
                return false;
            }

            queue.Enqueue(id);
        }

        var dependenciesToLoad = new List<JsonProperty>();
        // Visit only the dependency closure of packages actually declared by this project
        while (queue.TryDequeue(out var id))
        {
            if (!_targets.Remove(id, out var package))
            {
                return false;
            }

            dependenciesToLoad.Add(package);
            if (!package.Value.TryGetProperty("dependencies", out var dependencies))
            {
                continue;
            }

            foreach (var dependency in dependencies.EnumerateObject())
            {
                if (seen.Add(dependency.Name))
                {
                    queue.Enqueue(dependency.Name);
                }
            }
        }

        if (_targets.Count > 0 || cache.Read(dependenciesToLoad) is not { } references)
        {
            return false;
        }

        _references.AddRange(references);
        return true;
    }

    private bool MatchesPackage(XElement item, string id, JsonElement declarations)
    {
        var version = (string?)item.Attribute("Version");
        if (version == null || item.Attributes().Any(attribute => attribute.Name.LocalName is not ("Include" or "Version" or "PrivateAssets"))
            || item.Elements().Any(child => child.Name != "PrivateAssets" || child.HasAttributes || child.HasElements))
        {
            return false;
        }

        var package = declarations.GetProperty(id);
        var expected = $"{id}/{version}";
        return package.GetProperty("target").GetString() == "Package" && !package.TryGetProperty("aliases", out _)
            && package.GetProperty("version").GetString() == $"[{version}, )"
            && _targets.TryGetValue(id, out var target) && expected.Equals(target.Name, StringComparison.OrdinalIgnoreCase);
    }
}
