using System.Text.Json.Nodes;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Editing;

public class RestoredReferences
{
    private const string Invalid = "Could not verify restored inputs. Use --reference Library.dll or see edit --help project-references.";
    public List<string> Siblings { get; } = [];
    public List<string> Imports { get; } = [];
    public string? Framework { get; set; }

    public string? Read(string project, List<string> libraries, bool strict)
    {
        var directory = Path.GetDirectoryName(project);
        if (directory == null)
        {
            return Invalid;
        }

        var settings = XDocument.Load(project);
        Framework = (string?)settings.Descendants("TargetFramework").FirstOrDefault();
        var snapshot = Path.Combine(directory, "obj", "EditBear.references.json");
        if (strict && File.Exists(snapshot))
        {
            return new SnapshotReferences().Read(project, libraries);
        }

        var path = Path.Combine(directory, "obj", "project.assets.json");
        var cache = Path.Combine(directory, "obj", "project.nuget.cache");
        if (!File.Exists(path) || !File.Exists(cache))
        {
            return strict ? Invalid : null;
        }

        var assets = JsonNode.Parse(File.ReadAllText(path));
        var status = JsonNode.Parse(File.ReadAllText(cache));
        var restore = assets?["project"]?["restore"];
        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        var root = (string?)restore?["packagesPath"];
        if (Framework is not ("net10.0" or "net8.0") || (int?)assets?["version"] is not (3 or 4)
            || (bool?)status?["success"] != true || (string?)status?["projectFilePath"] != project
            || (string?)restore?["projectPath"] != project || root == null || !Path.IsPathFullyQualified(packages)
            || !Path.TrimEndingDirectorySeparator(root).Equals(Path.TrimEndingDirectorySeparator(packages), StringComparison.OrdinalIgnoreCase)
            || assets?["libraries"] is not JsonObject definitions || assets["targets"]?[Framework] is not JsonObject target)
        {
            return Invalid;
        }

        var configuration = ValidateSettings(settings, directory, target, definitions);
        if (configuration != null)
        {
            return configuration;
        }

        foreach (var library in target)
        {
            if ((string?)library.Value?["type"] == "project")
            {
                continue;
            }

            var definition = definitions[library.Key];
            var relative = (string?)definition?["path"];
            if (relative == null || relative != library.Key.ToLowerInvariant() || !Safe(relative))
            {
                return Invalid;
            }

            var folder = Path.Combine(packages, relative);
            var digestPath = Path.Combine(folder, ".nupkg.metadata");
            var digest = File.Exists(digestPath) ? (string?)JsonNode.Parse(File.ReadAllText(digestPath))?["contentHash"] : null;
            if (digest == null || digest != (string?)definition?["sha512"])
            {
                return Invalid;
            }

            if (library.Value?["compile"] is JsonObject compile && !AddAssets(folder, compile, libraries))
            {
                return Invalid;
            }
        }

        return null;
    }

    private bool Safe(string path)
    {
        return path.Split('/').All(p => p != "." && p != ".." && Regex.IsMatch(p, @"^[A-Za-z0-9_.+-]+$"));
    }

    private bool AddAssets(string folder, JsonObject compile, List<string> libraries)
    {
        foreach (var item in compile)
        {
            if (!item.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var path = Path.Combine(folder, item.Key);
            if (!Safe(item.Key) || !File.Exists(path) || new FileInfo(path).LinkTarget != null)
            {
                return false;
            }

            if (!libraries.Any(p => Path.GetFileName(p).Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)))
            {
                libraries.Add(path);
            }
        }

        return true;
    }

    private string? ValidateSettings(XDocument settings, string directory, JsonObject target, JsonObject definitions)
    {
        if (settings.Descendants().Attributes().Any(a => a.Name.LocalName is "Condition" or "Aliases"))
        {
            return Invalid;
        }

        foreach (var package in settings.Descendants("PackageReference"))
        {
            var key = $"{package.Attribute("Include")?.Value}/{package.Attribute("Version")?.Value}";
            if (target[key] == null)
            {
                return Invalid;
            }
        }

        foreach (var reference in settings.Descendants("ProjectReference"))
        {
            var include = (string?)reference.Attribute("Include");
            if (include == null || !include.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                return Invalid;
            }

            var file = Path.GetFullPath(include, directory);
            var matches = definitions.Any(d => (string?)d.Value?["type"] == "project" && (string?)d.Value?["path"] is string path
                && Path.GetFullPath(path, directory) == file);
            if (!matches || !File.Exists(file) || new FileInfo(file).LinkTarget != null)
            {
                return Invalid;
            }

            Siblings.Add(file);
        }

        foreach (var import in settings.Descendants("Using"))
        {
            var name = (string?)import.Attribute("Include");
            if (name == null || !Regex.IsMatch(name, @"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*$"))
            {
                return Invalid;
            }

            Imports.Add($"global using {name};");
        }

        return null;
    }

    public string? IncludeSiblings(List<MetadataReference> metadata, List<SourceChange> changes, List<MetadataReference> baseline)
    {
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        foreach (var project in Siblings)
        {
            var settings = XDocument.Load(project);
            var directory = new FileInfo(project).Directory;
            if (directory == null || settings.Descendants("ProjectReference").Any() || settings.Descendants("PackageReference").Any()
                || settings.Descendants().Attributes("Condition").Any() || (string?)settings.Descendants("TargetFramework").FirstOrDefault() != Framework)
            {
                return Invalid;
            }

            var files = new ProjectFiles().ReadFiles(directory, changes);
            var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Text, path: f.Path));
            var old = files.Select(f => CSharpSyntaxTree.ParseText(f.Original ?? f.Text, path: f.Path));
            var name = Path.GetFileNameWithoutExtension(project);
            var libraries = new CompilationReferences().Resolve(files, [], Framework);
            var compilation = CSharpCompilation.Create(name, trees, libraries, options);
            var original = CSharpCompilation.Create(name, old, libraries, options);
            var error = compilation.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (error != null)
            {
                return $"compiler error {error}";
            }

            metadata.Add(compilation.ToMetadataReference());
            baseline.Add(original.ToMetadataReference());
        }

        return null;
    }
}
