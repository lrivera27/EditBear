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
            var captured = Read(project, settings);

            if (captured is not Result<List<string>>.Success { Value: var libraries })
                return captured.PropagateFailure<ProjectLibraries>();

            var result = new ProjectLibraries { Framework = framework, Libraries = libraries };

            return new Result<ProjectLibraries>.Success(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException
            or System.Xml.XmlException or System.Text.Json.JsonException)
        {
            return new Result<ProjectLibraries>.Failure(exception.Message);
        }
    }

    private Result<List<string>> Read(string project, XDocument settings)
    {
        var libraries = new List<string>();
        var folder = new FileInfo(project).Directory;

        if (folder == null || folder
            .EnumerateFiles("*.csproj")
            .Count() != 1)
            return new Result<List<string>>.Failure(Invalid);

        var path = Path.Combine(folder.FullName, "obj", "EditBear.references.json");
        var json = File.ReadAllText(path);
        var snapshot = JsonNode.Parse(json);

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

        if (framework != "net10.0" || !File.Exists(target) || Path.GetFullPath(target) != target)
            return new Result<List<string>>.Failure(Invalid);

        var output = new FileInfo(target).Directory;
        var assembly = Path.GetFileNameWithoutExtension(project) + ".dll";
        var captured = File.GetLastWriteTimeUtc(path);

        if (output == null || Path.GetFileName(target) != assembly || output.Name != framework)
            return new Result<List<string>>.Failure(Invalid);

        if (output.Parent?.Name is not ("Debug" or "Release") || output.Parent.Parent?.Name != "bin"
            || output.Parent.Parent.Parent?.FullName != folder.FullName)
            return new Result<List<string>>.Failure(Invalid);

        var stale = File.GetLastWriteTimeUtc(target) > captured || File.GetLastWriteTimeUtc(project) > captured;

        if (stale || Linked(target, folder.FullName) || Linked(path, folder.FullName))
            return new Result<List<string>>.Failure(Invalid);

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in items)
        {
            if (entry is not JsonObject item)
                return new Result<List<string>>.Failure(Invalid);

            var name = Text(item, "Filename");

            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name) || !names.Add(name) || Text(item, "Extension") != ".dll")
                return new Result<List<string>>.Failure(Invalid);

            var reference = Text(item, "FrameworkReferenceName", "");

            if (reference == null)
                return new Result<List<string>>.Failure(Invalid);

            if (reference == "Microsoft.NETCore.App")
                continue;

            var resolved = reference == Framework
                ? AspNet(settings, item, name)
                : OutputReference(folder, output, item, name, captured);

            if (resolved is not Result<string>.Success { Value: var pathToLibrary })
                return resolved.PropagateFailure<List<string>>();

            libraries.Add(pathToLibrary);
        }

        return new Result<List<string>>.Success(libraries);
    }

    private string? Text(JsonObject fields, string key, string? missing = null)
    {
        var field = fields[key];

        if (field == null)
            return missing;

        return field is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private Result<string> OutputReference(
        DirectoryInfo folder,
        DirectoryInfo output,
        JsonObject item,
        string name,
        DateTime captured)
    {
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
        var runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var root = new DirectoryInfo(runtime).Parent?.Parent?.Parent;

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

        if (Text(item, "NuGetPackageId") != Framework + ".Ref" || framework != "net10.0")
            return new Result<string>.Failure($"Check the {Framework} reference and target.");

        var dll = Path.Combine(root.FullName, "packs", Framework + ".Ref", version, "ref", "net10.0", name + ".dll");

        if (!File.Exists(dll) || Text(item, "FullPath") != dll || Linked(dll, root.FullName)
            || AssemblyName.GetAssemblyName(dll).FullName != Text(item, "FusionName"))
            return new Result<string>.Failure($"Expected a matching {Framework} targeting pack.");

        return new Result<string>.Success(dll);
    }
}
