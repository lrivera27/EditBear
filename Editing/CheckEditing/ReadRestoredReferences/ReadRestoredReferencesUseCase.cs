using System.Text.Json.Nodes;
using System.Xml.Linq;
using System.Text.RegularExpressions;

namespace EditBear.Editing;

public class ReadRestoredReferencesUseCase(List<string> references) : IUseCase<ReadRestoredReferencesRequest, ProjectLibraries>
{
    private const string Invalid = "Could not verify restored inputs. Use --reference Library.dll or see edit --help project-references.";

    public Result<ProjectLibraries> Execute(ReadRestoredReferencesRequest request)
    {
        // Validate the project boundary before inspecting any restore artifacts
        var project = request.Project;

        if (request.Required && project == null)
            return new Result<ProjectLibraries>.Failure("Expected one project for --project-references.");

        // Standalone files and explicit libraries do not need a package restore
        if (project == null || references.Count != 0)
        {
            var explicitLibraries = new ProjectLibraries { Libraries = references };

            return new Result<ProjectLibraries>.Success(explicitLibraries);
        }

        try
        {
            // Match the restore artifacts to the current project and package cache
            return ReadPackagesForProject(project, request.Required);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Xml.XmlException or System.Text.Json.JsonException)
        {
            return new Result<ProjectLibraries>.Failure(exception.Message);
        }
    }

    private Result<ProjectLibraries> ReadPackagesForProject(string project, bool strict)
    {
        var directory = Path.GetDirectoryName(project);

        if (directory == null)
            return new Result<ProjectLibraries>.Failure(Invalid);

        var settings = XDocument.Load(project);
        var framework = settings
            .Descendants("TargetFramework")
            .FirstOrDefault()?.Value;
        var path = Path.Combine(directory, "obj", "project.assets.json");
        var cache = Path.Combine(directory, "obj", "project.nuget.cache");

        if (!File.Exists(path) || !File.Exists(cache))
        {
            var result = new ProjectLibraries { Framework = framework };

            return strict ? new Result<ProjectLibraries>.Failure(Invalid) : new Result<ProjectLibraries>.Success(result);
        }

        var assets = ReadJson(path);
        var status = ReadJson(cache);
        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? DefaultPackages();

        if (framework is not ("net10.0" or "net8.0") || assets == null || status == null)
            return new Result<ProjectLibraries>.Failure(Invalid);

        if (assets["version"] is not JsonValue version || !version.TryGetValue<int>(out var number) || number is not (3 or 4))
            return new Result<ProjectLibraries>.Failure(Invalid);

        if (assets["project"] is not JsonObject owner || owner["restore"] is not JsonObject restore)
            return new Result<ProjectLibraries>.Failure(Invalid);

        if (status["success"] is not JsonValue success || !success.TryGetValue<bool>(out var completed) || !completed)
            return new Result<ProjectLibraries>.Failure(Invalid);

        if (Text(status, "projectFilePath") != project || Text(restore, "projectPath") != project)
            return new Result<ProjectLibraries>.Failure(Invalid);

        var root = Text(restore, "packagesPath");

        if (root == null || !Path.IsPathFullyQualified(packages))
            return new Result<ProjectLibraries>.Failure(Invalid);

        var expected = Path.TrimEndingDirectorySeparator(packages);
        var actual = Path.TrimEndingDirectorySeparator(root);

        if (!actual.Equals(expected, SourcePaths.Comparison))
            return new Result<ProjectLibraries>.Failure(Invalid);

        if (assets["libraries"] is not JsonObject definitions || assets["targets"] is not JsonObject targets
            || targets[framework] is not JsonObject selected)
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

    private JsonObject? ReadJson(string path)
    {
        var contents = File.ReadAllText(path);

        return JsonNode.Parse(contents) as JsonObject;
    }

    private string? Text(JsonObject? fields, string key)
    {
        return fields?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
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
            if (library.Value is not JsonObject entry)
                return new Result<List<string>>.Failure(Invalid);

            var type = Text(entry, "type");

            if (type == "project")
                continue;

            if (type != "package")
                return new Result<List<string>>.Failure(Invalid);

            var definition = definitions[library.Key] as JsonObject;
            var relative = Text(definition, "path");

            if (relative == null || relative != library.Key.ToLowerInvariant() || !Safe(relative))
                return new Result<List<string>>.Failure(Invalid);

            var folder = Path.Combine(packages, relative);
            var digestPath = Path.Combine(folder, ".nupkg.metadata");
            var metadata = File.Exists(digestPath) ? ReadJson(digestPath) : null;
            var digest = Text(metadata, "contentHash");

            if (digest == null || digest != Text(definition, "sha512"))
                return new Result<List<string>>.Failure(Invalid);

            if (entry["compile"] == null)
                continue;

            if (entry["compile"] is not JsonObject compile)
                return new Result<List<string>>.Failure(Invalid);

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
            var matches = definitions.Any(d => d.Value is JsonObject item && Text(item, "type") == "project"
                && Text(item, "path") is string path && Path.GetFullPath(path, directory) == file);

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
}
