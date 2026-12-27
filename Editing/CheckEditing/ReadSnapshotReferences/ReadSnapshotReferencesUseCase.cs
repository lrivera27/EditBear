using System.Reflection;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace EditBear.Editing;

public class ReadSnapshotReferencesUseCase : IUseCase<string, ProjectLibraries>
{
    private const string Invalid = "Refresh obj/EditBear.references.json using a successful build.";
    private const string Framework = "Microsoft.AspNetCore.App";

    public Result<ProjectLibraries> Execute(string project)
    {
        try
        {
            // Read the target framework from the project that owns the snapshot
            var settings = XDocument.Load(project);
            var framework = settings
                .Descendants("TargetFramework")
                .FirstOrDefault()?.Value;

            // Accept the list only after verifying all captured assemblies
            var captured = Read(project, settings, framework);

            if (captured is not Result<List<string>>.Success { Value: var libraries })
                return captured.PropagateFailure<ProjectLibraries>();

            var result = new ProjectLibraries
            {
                Framework = framework,
                Libraries = libraries,
                IncludesFramework = framework == "net8.0"
            };

            return new Result<ProjectLibraries>.Success(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException
            or System.Xml.XmlException or System.Text.Json.JsonException)
        {
            return new Result<ProjectLibraries>.Failure(exception.Message);
        }
    }

    private Result<List<string>> Read(string project, XDocument settings, string? declared)
    {
        var libraries = new List<string>();
        var folder = new FileInfo(project).Directory;

        if (folder == null || folder
            .EnumerateFiles("*.csproj")
            .Count() != 1)
            return new Result<List<string>>.Failure(Invalid);

        var path = Path.Combine(folder.FullName, "obj", "EditBear.references.json");

        if (Linked(path, folder.FullName))
            return new Result<List<string>>.Failure(Invalid);

        var json = File.ReadAllText(path);
        var options = new System.Text.Json.JsonDocumentOptions { AllowDuplicateProperties = false };
        var snapshot = JsonNode.Parse(json, documentOptions: options);

        if (snapshot is not JsonObject data || data["Properties"] is not JsonObject properties)
            return new Result<List<string>>.Failure(Invalid);

        if (data["Items"] is not JsonObject references || references["ReferencePath"] is not JsonArray items)
            return new Result<List<string>>.Failure(Invalid);

        if (items.Count == 0)
            return new Result<List<string>>.Failure(Invalid);

        var target = Text(properties, "TargetPath");
        var framework = Text(properties, "TargetFramework", "net10.0");

        if (target == null || Text(properties, "MSBuildProjectFullPath") != project)
            return new Result<List<string>>.Failure(Invalid);

        var mismatched = framework != (declared ?? "net10.0");

        if (framework is not ("net10.0" or "net8.0") || mismatched)
            return new Result<List<string>>.Failure(Invalid);

        // Match known local outputs before passing a path from JSON to the file system
        var assembly = Path.GetFileNameWithoutExtension(project) + ".dll";
        var debug = Path.Combine(folder.FullName, "bin", "Debug", framework, assembly);
        var release = Path.Combine(folder.FullName, "bin", "Release", framework, assembly);

        if (target != debug && target != release)
            return new Result<List<string>>.Failure(Invalid);

        var output = new FileInfo(target).Directory;

        if (output == null)
            return new Result<List<string>>.Failure(Invalid);

        var captured = File.GetLastWriteTimeUtc(path);
        var stale = File.GetLastWriteTimeUtc(target) > captured || File.GetLastWriteTimeUtc(project) > captured;

        if (stale || !File.Exists(target) || Linked(target, folder.FullName))
            return new Result<List<string>>.Failure(Invalid);

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFileNameWithoutExtension(project) };
        var netEight = framework == "net8.0";
        var runtime = false;
        string? pack = null;

        foreach (var entry in items)
        {
            if (entry is not JsonObject item)
                return new Result<List<string>>.Failure(Invalid);

            var name = Text(item, "Filename");

            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name) || !names.Add(name) || Text(item, "Extension") != ".dll")
                return new Result<List<string>>.Failure(Invalid);

            var reference = Text(item, "FrameworkReferenceName", "");

            var recorded = Text(item, "FullPath");

            if (reference == null || item.ContainsKey("Aliases") || recorded == null || !Path.IsPathFullyQualified(recorded))
                return new Result<List<string>>.Failure(Invalid);

            if (Path.GetFileName(recorded) != name + ".dll")
                return new Result<List<string>>.Failure(Invalid);

            var core = reference == "Microsoft.NETCore.App";
            var directory = Path.GetDirectoryName(recorded);

            if (core && Path.GetFileName(directory) != framework)
                return new Result<List<string>>.Failure(Invalid);

            if (core && !netEight)
                continue;

            if (core)
                pack ??= directory;

            var resolved = reference switch
            {
                "Microsoft.NETCore.App" => CopiedFramework(output, item, name, pack, captured),
                Framework => AspNet(settings, item, name),
                _ => OutputReference(folder, output, item, name, captured)
            };

            if (resolved is not Result<string>.Success { Value: var pathToLibrary })
                return resolved.PropagateFailure<List<string>>();

            runtime |= core && name == "System.Runtime";
            libraries.Add(pathToLibrary);
        }

        if (libraries.Count == 0 || netEight && !runtime)
            return new Result<List<string>>.Failure(Invalid);

        return new Result<List<string>>.Success(libraries);
    }

    private string? Text(JsonObject fields, string key, string? missing = null)
    {
        var field = fields[key];

        if (field == null)
            return missing;

        return field is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private Result<string> CopiedFramework(
        DirectoryInfo output,
        JsonObject item,
        string name,
        string? pack,
        DateTime captured)
    {
        // Use only the copy from PreserveCompilationContext, never the snapshot's absolute path
        var recorded = Text(item, "FullPath");
        var directory = Path.GetDirectoryName(recorded);
        var parent = Path.GetDirectoryName(directory);
        var version = Text(item, "NuGetPackageVersion");
        var package = Text(item, "NuGetPackageId");

        if (directory != pack || Path.GetFileName(parent) != "ref" || package != "Microsoft.NETCore.App.Ref")
            return new Result<string>.Failure(Invalid);

        if (version == null || !version.StartsWith("8.0.", StringComparison.Ordinal))
            return new Result<string>.Failure(Invalid);

        var path = Path.Combine(output.FullName, "refs", name + ".dll");

        if (!File.Exists(path) || Linked(path, output.FullName) || File.GetLastWriteTimeUtc(path) > captured)
            return new Result<string>.Failure(Invalid);

        var identity = AssemblyName.GetAssemblyName(path);
        var wrongRuntime = name == "System.Runtime" && identity.Version?.Major != 8;

        if (wrongRuntime || identity.Name != name || identity.FullName != Text(item, "FusionName"))
            return new Result<string>.Failure(Invalid);

        return new Result<string>.Success(path);
    }

    private Result<string> OutputReference(
        DirectoryInfo folder,
        DirectoryInfo output,
        JsonObject item,
        string name,
        DateTime captured)
    {
        var asset = Text(item, "PathInPackage");

        if (asset != null && !asset.StartsWith("lib/", StringComparison.Ordinal))
            return new Result<string>.Failure(Invalid);

        var dll = Path.Combine(output.FullName, name + ".dll");

        if (!File.Exists(dll) || Linked(dll, folder.FullName) || File.GetLastWriteTimeUtc(dll) > captured
            || AssemblyName.GetAssemblyName(dll).FullName != Text(item, "FusionName"))
            return new Result<string>.Failure(Invalid);

        return new Result<string>.Success(dll);
    }

    private bool Linked(string file, string root)
    {
        var path = file;

        while (path != null && path != root)
        {
            if (File
                .GetAttributes(path)
                .HasFlag(FileAttributes.ReparsePoint))
                return true;

            path = Path.GetDirectoryName(path);
        }

        return path == null;
    }

    private Result<string> AspNet(XDocument settings, JsonObject item, string name)
    {
        var refs = settings
            .Descendants("FrameworkReference")
            .ToList();
        var version = Text(item, "NuGetPackageVersion");
        var installation = new DotNetInstallation();
        var root = installation.Root();

        var conditional = settings
            .Descendants()
            .Attributes("Condition")
            .Any();
        var framework = settings
            .Descendants("TargetFramework")
            .FirstOrDefault()?.Value;
        var supported = refs.Count == 1 && refs[0].Attribute("Include")?.Value == Framework && !conditional;

        if (!supported || root == null || version == null || version != Path.GetFileName(version))
            return new Result<string>.Failure($"Check the {Framework} reference and target.");

        if (Text(item, "NuGetPackageId") != Framework + ".Ref" || framework is not ("net8.0" or "net10.0"))
            return new Result<string>.Failure($"Check the {Framework} reference and target.");

        if (!Version.TryParse(version, out var patch) || patch.Build < 0 || patch.ToString(3) != version)
            return new Result<string>.Failure($"Check the {Framework} reference and target.");

        if ($"net{patch.Major}.{patch.Minor}" != framework || Text(item, "FrameworkReferenceVersion") != version)
            return new Result<string>.Failure($"Check the {Framework} reference and target.");

        var dll = Path.Combine(root.FullName, "packs", Framework + ".Ref", version, "ref", framework, name + ".dll");

        if (!File.Exists(dll) || Text(item, "FullPath") != dll || Linked(dll, root.FullName)
            || AssemblyName.GetAssemblyName(dll).FullName != Text(item, "FusionName"))
            return new Result<string>.Failure($"Expected a matching {Framework} targeting pack.");

        return new Result<string>.Success(dll);
    }
}
