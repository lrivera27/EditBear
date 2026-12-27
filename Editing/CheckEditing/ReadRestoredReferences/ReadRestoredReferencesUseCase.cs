using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EditBear.Editing;

public class ReadRestoredReferencesUseCase(List<string> references) : IUseCase<ReadRestoredReferencesRequest, ProjectLibraries>
{
    private const string Invalid = "Could not verify restored inputs. Refresh the project's restore or use --reference Library.dll. See edit --help project-references.";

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
            var root = ReadPackagesForProject(project, request.Required);

            if (root is not Result<RestoredProject>.Success { Value: var inputs })
                return root.PropagateFailure<ProjectLibraries>();

            if (inputs.Direct.Count == 0)
                return new Result<ProjectLibraries>.Success(inputs.Libraries);

            // Resolve each reachable project from its own restore, dependencies first
            return ResolveProjects(project, inputs);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Xml.XmlException or JsonException)
        {
            return new Result<ProjectLibraries>.Failure(exception.Message);
        }
    }

    private Result<ProjectLibraries> ResolveProjects(string project, RestoredProject inputs)
    {
        var pending = new Stack<string>();
        var projects = new Dictionary<string, RestoredProject>(SourcePaths.Comparer) { [project] = inputs };
        var completed = new Dictionary<string, ProjectLibraries>(SourcePaths.Comparer);
        pending.Push(project);

        while (pending.TryPeek(out var path))
        {
            var current = projects[path];
            var next = current.Direct.FirstOrDefault(child => !completed.ContainsKey(child));

            if (next == null)
            {
                var libraries = WithDependencies(current, completed);
                completed.Add(path, libraries);
                pending.Pop();

                continue;
            }

            if (projects.ContainsKey(next))
                return new Result<ProjectLibraries>.Failure($"Circular project reference to {next}.");

            var read = ReadPackagesForProject(next, false, inputs.Libraries.Framework);

            if (read is not Result<RestoredProject>.Success { Value: var dependency })
            {
                var failure = read.PropagateFailure<ProjectLibraries>();

                return new Result<ProjectLibraries>.Failure($"{next}: {failure.Error}");
            }

            projects.Add(next, dependency);
            pending.Push(next);
        }

        foreach (var entry in completed)
        {
            var node = projects[entry.Key];

            if (!MatchesDependencies(node, entry.Value.Siblings, projects))
                return new Result<ProjectLibraries>.Failure($"{entry.Key}: {Invalid}");
        }

        var root = completed[project];
        completed.Remove(project);
        root.RestoredProjects = completed;

        return new Result<ProjectLibraries>.Success(root);
    }

    private bool MatchesDependencies(
        RestoredProject owner,
        List<string> dependencies,
        Dictionary<string, RestoredProject> projects)
    {
        if (owner.Recorded.Count != dependencies.Count)
            return false;

        foreach (var path in dependencies)
        {
            if (!owner.Recorded.TryGetValue(path, out var record))
                return false;

            var child = projects[path];

            if (record.Dependencies.Count != child.PublicPackages.Count + child.Direct.Count)
                return false;

            if (child.PublicPackages.Any(pair => record.Dependencies.GetValueOrDefault(pair.Key) != pair.Value))
                return false;

            var projectNames = child.Direct.Select(reference => owner.Recorded.GetValueOrDefault(reference)?.Name);

            if (projectNames.Any(name => name == null || !record.Dependencies.ContainsKey(name)))
                return false;
        }

        return true;
    }

    private ProjectLibraries WithDependencies(RestoredProject node, Dictionary<string, ProjectLibraries> completed)
    {
        var dependencies = node.Direct
            .SelectMany(path => completed[path].Siblings.Append(path))
            .Distinct(SourcePaths.Comparer)
            .ToList();

        var inputs = node.Libraries;

        return new ProjectLibraries
        {
            Framework = inputs.Framework,
            Libraries = inputs.Libraries,
            Imports = inputs.Imports,
            Siblings = dependencies
        };
    }

    private Result<RestoredProject> ReadPackagesForProject(
        string project,
        bool strict,
        string? parentFramework = null)
    {
        var directory = Path.GetDirectoryName(project);

        if (directory == null)
            return new Result<RestoredProject>.Failure(Invalid);

        var settings = XDocument.Load(project);
        var framework = settings
            .Descendants("TargetFramework")
            .FirstOrDefault()?.Value;

        if (parentFramework != null && framework != parentFramework)
            return new Result<RestoredProject>.Failure(Invalid);

        var path = Path.Combine(directory, "obj", "project.assets.json");
        var cache = Path.Combine(directory, "obj", "project.nuget.cache");

        if (!File.Exists(path) || !File.Exists(cache))
            return WithoutRestore(settings, framework, strict, parentFramework != null);

        if (framework is not ("net10.0" or "net8.0"))
            return new Result<RestoredProject>.Failure(Invalid);

        var assets = ReadJson(path);
        var status = ReadJson(cache);
        var source = ReadTarget(project, framework, assets, status);

        if (source == null)
            return new Result<RestoredProject>.Failure(Invalid);

        return ReadInputs(directory, settings, framework, source);
    }

    private RestoreTarget? ReadTarget(
        string project,
        string framework,
        JsonObject? assets,
        JsonObject? status)
    {
        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? DefaultPackages();

        if (assets == null || status == null)
            return null;

        if (assets["version"] is not JsonValue version || !version.TryGetValue<int>(out var number) || number is not (3 or 4))
            return null;

        if (assets["project"] is not JsonObject owner || owner["restore"] is not JsonObject restore)
            return null;

        if (status["success"] is not JsonValue success || !success.TryGetValue<bool>(out var completed) || !completed)
            return null;

        if (Text(status, "projectFilePath") != project || Text(restore, "projectPath") != project)
            return null;

        var root = Text(restore, "packagesPath");

        if (root == null || !Path.IsPathFullyQualified(packages))
            return null;

        var expected = Path.TrimEndingDirectorySeparator(packages);
        var actual = Path.TrimEndingDirectorySeparator(root);

        if (!actual.Equals(expected, SourcePaths.Comparison))
            return null;

        if (assets["libraries"] is not JsonObject definitions || assets["targets"] is not JsonObject targets
            || targets[framework] is not JsonObject selected)
            return null;

        var declared = (owner["frameworks"] as JsonObject)?[framework] as JsonObject;
        var directPackages = declared?["dependencies"] as JsonObject;
        var references = (restore["frameworks"] as JsonObject)?[framework] as JsonObject;
        var directProjects = references?["projectReferences"] as JsonObject;

        return new RestoreTarget
        {
            PackageDirectory = packages,
            Definitions = definitions,
            Selected = selected,
            DirectPackages = directPackages,
            DirectProjects = directProjects
        };
    }

    private Result<RestoredProject> ReadInputs(
        string directory,
        XDocument settings,
        string framework,
        RestoreTarget target)
    {
        var exported = PublicPackages(settings, target.Selected, target.DirectPackages);

        if (exported is not Result<Dictionary<string, string>>.Success { Value: var visible })
            return exported.PropagateFailure<RestoredProject>();

        var resolved = ReadPackages(target.Selected, target.Definitions, target.PackageDirectory);

        if (resolved is not Result<List<string>>.Success { Value: var files })
            return resolved.PropagateFailure<RestoredProject>();

        var libraries = new ProjectLibraries { Framework = framework, Libraries = files };
        var configuration = ReadSettings(settings, libraries);

        if (configuration is not Result<ProjectLibraries>.Success { Value: var inputs })
            return configuration.PropagateFailure<RestoredProject>();

        var recorded = ProjectRecords(target.Selected, target.Definitions, directory);

        if (recorded is not Result<Dictionary<string, RecordedProject>>.Success { Value: var paths })
            return recorded.PropagateFailure<RestoredProject>();

        var matched = MatchProjects(settings, directory, target.DirectProjects, paths);

        if (matched is not Result<List<string>>.Success { Value: var referencesInOrder })
            return matched.PropagateFailure<RestoredProject>();

        var result = new RestoredProject
        {
            Libraries = inputs,
            Direct = referencesInOrder,
            Recorded = paths,
            PublicPackages = visible
        };

        return new Result<RestoredProject>.Success(result);
    }

    private Result<RestoredProject> WithoutRestore(
        XDocument settings,
        string? framework,
        bool strict,
        bool dependency)
    {
        if (strict)
            return new Result<RestoredProject>.Failure(Invalid);

        var libraries = new ProjectLibraries { Framework = framework };

        if (!dependency)
        {
            var sourceOnly = new RestoredProject { Libraries = libraries };

            return new Result<RestoredProject>.Success(sourceOnly);
        }

        var references = settings
            .Descendants()
            .Any(element => element.Name == "ProjectReference" || element.Name == "PackageReference");

        if (references)
            return new Result<RestoredProject>.Failure(Invalid);

        var configured = ReadSettings(settings, libraries);

        if (configured is not Result<ProjectLibraries>.Success { Value: var inputs })
            return configured.PropagateFailure<RestoredProject>();

        var leaf = new RestoredProject { Libraries = inputs };

        return new Result<RestoredProject>.Success(leaf);
    }

    private JsonObject? ReadJson(string path)
    {
        var contents = File.ReadAllText(path);
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false };

        return JsonNode.Parse(contents, documentOptions: options) as JsonObject;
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

    private Result<Dictionary<string, string>> PublicPackages(
        XDocument settings,
        JsonObject target,
        JsonObject? declared)
    {
        var packages = settings
            .Descendants("PackageReference")
            .ToList();

        if (packages.Count != (declared?.Count ?? 0))
            return new Result<Dictionary<string, string>>.Failure(Invalid);

        var visible = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var package in packages)
        {
            var name = (string?)package.Attribute("Include");
            var version = (string?)package.Attribute("Version");

            if (name == null || version == null || declared?[name] is not JsonObject restore)
                return new Result<Dictionary<string, string>>.Failure(Invalid);

            if (target[$"{name}/{version}"] is not JsonObject item || Text(item, "type") != "package")
                return new Result<Dictionary<string, string>>.Failure(Invalid);

            if (!VerifiedAssets(package, restore))
                return new Result<Dictionary<string, string>>.Failure(Invalid);

            var access = Text(restore, "suppressParent");

            if (string.Equals(access, "all", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!visible.TryAdd(name, version))
                return new Result<Dictionary<string, string>>.Failure(Invalid);
        }

        return new Result<Dictionary<string, string>>.Success(visible);
    }

    private bool VerifiedAssets(XElement package, JsonObject restore)
    {
        var privacy = AssetValues(package, "PrivateAssets");
        var includes = AssetValues(package, "IncludeAssets");
        var excludes = AssetValues(package, "ExcludeAssets");

        if (privacy.Count > 1 || includes.Count > 1 || excludes.Count > 1)
            return false;

        var access = privacy.FirstOrDefault();
        var recorded = Text(restore, "suppressParent");

        if (!string.Equals(access ?? "none", recorded ?? "none", StringComparison.OrdinalIgnoreCase))
            return false;

        var hidden = string.Equals(access, "all", StringComparison.OrdinalIgnoreCase);
        var exposed = access == null || access.Equals("none", StringComparison.OrdinalIgnoreCase);

        if (!hidden && !exposed)
            return false;

        var include = includes.FirstOrDefault();
        var exclude = excludes.FirstOrDefault();
        var compiled = ContainsCompile(include ?? "all") && !ContainsCompile(exclude ?? "none");
        var restored = Text(restore, "include");

        // Partial compile propagation cannot be inferred from a parent's package version alone
        if (!hidden && !compiled)
            return false;

        return compiled == ContainsCompile(restored ?? "all");
    }

    private List<string> AssetValues(XElement package, string name)
    {
        var attributes = package
            .Attributes()
            .Where(attribute => attribute.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(attribute => attribute.Value.Trim());
        var elements = package
            .Elements()
            .Where(element => element.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(element => element.Value.Trim());

        return [.. attributes, .. elements];
    }

    private bool ContainsCompile(string assets)
    {
        return assets
            .Split([';', ','], StringSplitOptions.TrimEntries)
            .Any(asset => asset.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                asset.Equals("compile", StringComparison.OrdinalIgnoreCase));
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

    private Result<ProjectLibraries> ReadSettings(XDocument settings, ProjectLibraries libraries)
    {
        var unsupported = settings
            .Descendants()
            .Attributes()
            .Any(attribute => attribute.Name.LocalName.Equals("Condition", StringComparison.OrdinalIgnoreCase) ||
                attribute.Name.LocalName.Equals("Aliases", StringComparison.OrdinalIgnoreCase));

        var aliased = settings
            .Descendants()
            .Any(element => element.Name.LocalName.Equals("Aliases", StringComparison.OrdinalIgnoreCase));

        if (unsupported || aliased)
            return new Result<ProjectLibraries>.Failure(Invalid);

        var customVisibility = settings
            .Descendants()
            .Where(element => element.Name.LocalName.Equals("DisableTransitiveProjectReferences", StringComparison.OrdinalIgnoreCase))
            .Any(element => !element.Value.Equals("false", StringComparison.OrdinalIgnoreCase));

        if (customVisibility)
            return new Result<ProjectLibraries>.Failure(Invalid);

        var imports = new List<string>();

        foreach (var import in settings.Descendants("Using"))
        {
            var name = (string?)import.Attribute("Include");

            if (name == null || !Regex.IsMatch(name, @"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*$"))
                return new Result<ProjectLibraries>.Failure(Invalid);

            imports.Add($"global using {name};");
        }

        var inputs = new ProjectLibraries
        {
            Framework = libraries.Framework,
            Libraries = libraries.Libraries,
            Imports = imports
        };

        return new Result<ProjectLibraries>.Success(inputs);
    }

    private Result<Dictionary<string, RecordedProject>> ProjectRecords(
        JsonObject target,
        JsonObject definitions,
        string directory)
    {
        var paths = new Dictionary<string, RecordedProject>(SourcePaths.Comparer);

        foreach (var item in target)
        {
            if (item.Value is not JsonObject entry || Text(entry, "type") != "project")
                continue;

            var definition = definitions[item.Key] as JsonObject;
            var path = Text(definition, "path");

            if (Text(definition, "type") != "project" || path == null || path != Text(definition, "msbuildProject"))
                return new Result<Dictionary<string, RecordedProject>>.Failure(Invalid);

            var full = ProjectPath(path, directory);
            var record = ReadProjectRecord(item.Key, entry);

            if (full == null || record == null || !paths.TryAdd(full, record))
                return new Result<Dictionary<string, RecordedProject>>.Failure(Invalid);
        }

        return new Result<Dictionary<string, RecordedProject>>.Success(paths);
    }

    private RecordedProject? ReadProjectRecord(string key, JsonObject entry)
    {
        var name = key.Split('/')[0];
        var record = new RecordedProject { Name = name };

        if (entry["dependencies"] == null)
            return record;

        if (entry["dependencies"] is not JsonObject required)
            return null;

        foreach (var dependency in required)
        {
            var version = Text(required, dependency.Key);

            if (version == null || !record.Dependencies.TryAdd(dependency.Key, version))
                return null;
        }

        return record;
    }

    private Result<List<string>> MatchProjects(
        XDocument settings,
        string directory,
        JsonObject? direct,
        Dictionary<string, RecordedProject> recorded)
    {
        var references = settings
            .Descendants("ProjectReference")
            .ToList();

        if (references.Count != (direct?.Count ?? 0))
            return new Result<List<string>>.Failure(Invalid);

        if (references.Count == 0 && recorded.Count != 0)
            return new Result<List<string>>.Failure(Invalid);

        var projects = new List<string>();
        var seen = new HashSet<string>(SourcePaths.Comparer);

        foreach (var reference in references)
        {
            var attributes = reference
                .Attributes()
                .Count();

            if (reference.HasElements || attributes != 1)
                return new Result<List<string>>.Failure(Invalid);

            var include = (string?)reference.Attribute("Include");
            var path = ProjectPath(include, directory);

            if (path == null || !recorded.ContainsKey(path) || !seen.Add(path))
                return new Result<List<string>>.Failure(Invalid);

            var known = direct?[path] as JsonObject;
            var restoredPath = Text(known, "projectPath");

            if (!path.Equals(restoredPath, SourcePaths.Comparison))
                return new Result<List<string>>.Failure(Invalid);

            if (!File.Exists(path) || new FileInfo(path).LinkTarget != null)
                return new Result<List<string>>.Failure(Invalid);

            projects.Add(path);
        }

        return new Result<List<string>>.Success(projects);
    }

    private string? ProjectPath(string? include, string directory)
    {
        if (include == null || !include.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            return null;

        var normalized = include.Replace('\\', Path.DirectorySeparatorChar);

        var network = normalized.StartsWith("//") || normalized.StartsWith(@"\\");
        var expression = normalized.IndexOfAny(['\0', '*', '?', '$', ';']) >= 0;

        if (network || expression)
            return null;

        return Path.GetFullPath(normalized, directory);
    }
}
