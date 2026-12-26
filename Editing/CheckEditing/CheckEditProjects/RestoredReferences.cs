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

    public Result<ProjectLibraries> Read(EditProject target, List<string> references)
    {
        var project = target.Project;

        if (target.RequireRestoredReferences && project == null)
            return new Result<ProjectLibraries>.Failure("Expected one project for --project-references.");

        if (project == null || references.Count != 0)
        {
            var explicitLibraries = new ProjectLibraries { Libraries = references };

            return new Result<ProjectLibraries>.Success(explicitLibraries);
        }

        var directory = Path.GetDirectoryName(project);

        if (directory == null)
            return new Result<ProjectLibraries>.Failure(Invalid);

        var settings = XDocument.Load(project);
        var framework = settings
            .Descendants("TargetFramework")
            .FirstOrDefault()?.Value;
        var snapshot = Path.Combine(directory, "obj", "EditBear.references.json");
        var strict = target.RequireRestoredReferences;

        if (strict && File.Exists(snapshot))
            return ReadSnapshot(project, framework);

        var path = Path.Combine(directory, "obj", "project.assets.json");
        var cache = Path.Combine(directory, "obj", "project.nuget.cache");

        if (!File.Exists(path) || !File.Exists(cache))
        {
            var result = new ProjectLibraries { Framework = framework };

            return strict ? new Result<ProjectLibraries>.Failure(Invalid) : new Result<ProjectLibraries>.Success(result);
        }

        var assets = ReadJson(path);
        var status = ReadJson(cache);
        var restore = assets?["project"]?["restore"];
        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? DefaultPackages();
        var root = (string?)restore?["packagesPath"];

        if (framework is not ("net10.0" or "net8.0") || (int?)assets?["version"] is not (3 or 4))
            return new Result<ProjectLibraries>.Failure(Invalid);

        if ((bool?)status?["success"] != true || (string?)status?["projectFilePath"] != project
            || (string?)restore?["projectPath"] != project)
            return new Result<ProjectLibraries>.Failure(Invalid);

        if (root == null || !Path.IsPathFullyQualified(packages))
            return new Result<ProjectLibraries>.Failure(Invalid);

        var expected = Path.TrimEndingDirectorySeparator(packages);
        var actual = Path.TrimEndingDirectorySeparator(root);

        if (!actual.Equals(expected, SourcePaths.Comparison))
            return new Result<ProjectLibraries>.Failure(Invalid);

        if (assets?["libraries"] is not JsonObject definitions || assets["targets"]?[framework] is not JsonObject selected)
            return new Result<ProjectLibraries>.Failure(Invalid);

        var configuration = ReadSettings(settings, directory, selected, definitions);

        if (configuration is not Result<ProjectLibraries>.Success { Value: var inputs })
            return configuration;

        var packagesResult = ReadPackages(selected, definitions, packages);

        if (packagesResult is not Result<List<string>>.Success { Value: var resolved })
            return packagesResult.PropagateFailure<ProjectLibraries>();

        var restored = new ProjectLibraries
        {
            Framework = framework,
            Libraries = resolved,
            Siblings = inputs.Siblings,
            Imports = inputs.Imports
        };

        return new Result<ProjectLibraries>.Success(restored);
    }

    private Result<ProjectLibraries> ReadSnapshot(string project, string? framework)
    {
        var captured = new SnapshotReferences().Read(project);

        if (captured is not Result<List<string>>.Success { Value: var libraries })
            return captured.PropagateFailure<ProjectLibraries>();

        var result = new ProjectLibraries { Framework = framework, Libraries = libraries };

        return new Result<ProjectLibraries>.Success(result);
    }

    private JsonNode? ReadJson(string path)
    {
        var contents = File.ReadAllText(path);

        return JsonNode.Parse(contents);
    }

    private string DefaultPackages()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        return Path.Combine(profile, ".nuget", "packages");
    }

    private Result<List<string>> ReadPackages(JsonObject target, JsonObject definitions, string packages)
    {
        var libraries = new List<string>();

        foreach (var library in target)
        {
            if ((string?)library.Value?["type"] == "project")
                continue;

            var definition = definitions[library.Key];
            var relative = (string?)definition?["path"];

            if (relative == null || relative != library.Key.ToLowerInvariant() || !Safe(relative))
                return new Result<List<string>>.Failure(Invalid);

            var folder = Path.Combine(packages, relative);
            var digestPath = Path.Combine(folder, ".nupkg.metadata");
            var digest = File.Exists(digestPath) ? (string?)ReadJson(digestPath)?["contentHash"] : null;

            if (digest == null || digest != (string?)definition?["sha512"])
                return new Result<List<string>>.Failure(Invalid);

            if (library.Value?["compile"] is not JsonObject compile)
                continue;

            var assets = ReadAssets(folder, compile);

            if (assets is not Result<List<string>>.Success { Value: var files })
                return assets;

            libraries.AddRange(files);
        }

        var distinct = libraries
            .DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new Result<List<string>>.Success(distinct);
    }

    private bool Safe(string path)
    {
        return path
            .Split('/')
            .All(p => p != "." && p != ".." && Regex.IsMatch(p, @"^[A-Za-z0-9_.+-]+$"));
    }

    private Result<List<string>> ReadAssets(string folder, JsonObject compile)
    {
        var libraries = new List<string>();

        foreach (var item in compile)
        {
            if (!item.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                continue;

            var path = Path.Combine(folder, item.Key);

            if (!Safe(item.Key) || !File.Exists(path) || new FileInfo(path).LinkTarget != null)
                return new Result<List<string>>.Failure(Invalid);

            libraries.Add(path);
        }

        return new Result<List<string>>.Success(libraries);
    }

    private Result<ProjectLibraries> ReadSettings(XDocument settings, string directory, JsonObject target, JsonObject definitions)
    {
        var result = new ProjectLibraries();

        if (settings
            .Descendants()
            .Attributes()
            .Any(a => a.Name.LocalName is "Condition" or "Aliases"))
            return new Result<ProjectLibraries>.Failure(Invalid);

        foreach (var package in settings.Descendants("PackageReference"))
        {
            var key = $"{package.Attribute("Include")?.Value}/{package.Attribute("Version")?.Value}";

            if (target[key] == null)
                return new Result<ProjectLibraries>.Failure(Invalid);
        }

        foreach (var reference in settings.Descendants("ProjectReference"))
        {
            var include = (string?)reference.Attribute("Include");

            if (include == null || !include.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                return new Result<ProjectLibraries>.Failure(Invalid);

            var file = Path.GetFullPath(include, directory);
            var matches = definitions.Any(d => (string?)d.Value?["type"] == "project" && (string?)d.Value?["path"] is string path
                && Path.GetFullPath(path, directory) == file);

            if (!matches || !File.Exists(file) || new FileInfo(file).LinkTarget != null)
                return new Result<ProjectLibraries>.Failure(Invalid);

            result.Siblings.Add(file);
        }

        foreach (var import in settings.Descendants("Using"))
        {
            var name = (string?)import.Attribute("Include");

            if (name == null || !Regex.IsMatch(name, @"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*$"))
                return new Result<ProjectLibraries>.Failure(Invalid);

            result.Imports.Add($"global using {name};");
        }

        return new Result<ProjectLibraries>.Success(result);
    }

    public Result<ProjectMetadata> IncludeSiblings(
        ProjectLibraries inputs,
        List<MetadataReference> resolved,
        List<SourceChange> changes)
    {
        var result = new ProjectMetadata { Current = [.. resolved], Original = [.. resolved] };
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);

        foreach (var project in inputs.Siblings)
        {
            var settings = XDocument.Load(project);
            var directory = new FileInfo(project).Directory;
            var framework = settings
                .Descendants("TargetFramework")
                .FirstOrDefault()?.Value;
            var conditional = settings
                .Descendants()
                .Attributes("Condition")
                .Any();
            var references = settings
                .Descendants()
                .Any(element => element.Name == "ProjectReference" || element.Name == "PackageReference");

            if (directory == null || references || conditional || framework != inputs.Framework)
                return new Result<ProjectMetadata>.Failure(Invalid);

            var files = new ProjectFiles().ReadFiles(directory, changes);
            var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Text, path: f.Path));
            var old = files.Select(f => CSharpSyntaxTree.ParseText(f.Original ?? f.Text, path: f.Path));
            var name = Path.GetFileNameWithoutExtension(project);
            var libraries = new CompilationReferences().Resolve(files, [], inputs.Framework);
            var compilation = CSharpCompilation.Create(name, trees, libraries, options);
            var original = CSharpCompilation.Create(name, old, libraries, options);
            var error = compilation
                .GetDiagnostics()
                .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

            if (error != null)
                return new Result<ProjectMetadata>.Failure($"compiler error {error}");

            var currentReference = compilation.ToMetadataReference();
            var originalReference = original.ToMetadataReference();
            result.Current.Add(currentReference);
            result.Original.Add(originalReference);
        }

        return new Result<ProjectMetadata>.Success(result);
    }
}
