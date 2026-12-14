using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace EditBear.EditSource;

internal class EditProjectReferences
{
    private const string AspNet = "Microsoft.AspNetCore.App";
    private const string Refresh = "Refresh obj/EditBear.references.json with a trusted build. See edit --help project-references.";

    public bool IncludesFramework { get; private set; }

    public string Load(string root, List<string> references)
    {
        var directory = new DirectoryInfo(root);
        if (root.StartsWith(@"\\", StringComparison.Ordinal) || HasLinkedAncestor(directory))
        {
            return "Choose a local project without links.";
        }

        var projects = directory.EnumerateFiles("*.csproj").Take(2).ToList();
        if (projects is not [var project] || Linked(project))
        {
            return "Choose a folder with one local C# project.";
        }

        var obj = new DirectoryInfo(Path.Combine(root, "obj"));
        var snapshot = new FileInfo(Path.Combine(obj.FullName, "EditBear.references.json"));
        if (!obj.Exists || Linked(obj) || !snapshot.Exists || Linked(snapshot)
            || snapshot.Length > 8 * 1024 * 1024 || snapshot.LastWriteTimeUtc < project.LastWriteTimeUtc)
        {
            return Refresh;
        }

        try
        {
            using var input = snapshot.OpenRead();
            var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
            using var document = JsonDocument.Parse(input, options);
            var properties = document.RootElement.GetProperty("Properties");
            var target = properties.GetProperty("TargetPath").GetString();
            // Existing .NET 10 snapshots predate the TargetFramework property
            var framework = properties.TryGetProperty("TargetFramework", out var tfm) ? tfm.GetString() : "net10.0";
            if (framework is not ("net8.0" or "net10.0")
                || properties.GetProperty("MSBuildProjectFullPath").GetString() != project.FullName
                || FindOutput(project, target, framework) is not { } output || output.LastWriteTimeUtc > snapshot.LastWriteTimeUtc)
            {
                return Refresh;
            }

            IncludesFramework = framework == "net8.0";
            var items = document.RootElement.GetProperty("Items").GetProperty("ReferencePath");
            return ReadReferences(items, project, output, snapshot.LastWriteTimeUtc, references);
        }
        catch (Exception error) when (error is JsonException or XmlException or KeyNotFoundException or InvalidOperationException or BadImageFormatException)
        {
            return Refresh;
        }
    }

    // Compare with known local outputs. Never follow paths supplied by the JSON.
    private static FileInfo? FindOutput(FileInfo project, string? target, string framework)
    {
        if (project.DirectoryName is not { } root)
        {
            return null;
        }

        var name = Path.ChangeExtension(project.Name, ".dll");
        foreach (var configuration in new[] { "Debug", "Release" })
        {
            var path = Path.Combine(root, "bin", configuration, framework, name);
            if (path != target)
            {
                continue;
            }

            var output = new FileInfo(path);
            if (output.Directory is not { } directory || HasLinkedAncestor(directory) || !output.Exists || Linked(output))
            {
                return null;
            }

            var identity = AssemblyName.GetAssemblyName(output.FullName);
            return identity.Name + ".dll" == name ? output : null;
        }

        return null;
    }

    private string ReadReferences(
        JsonElement items,
        FileInfo project,
        FileInfo output,
        DateTime captured,
        List<string> references)
    {
        if (output.Directory is not { } directory)
        {
            return Refresh;
        }

        // PreserveCompilationContext copies the build's targeting pack beside the project output
        var pack = new DirectoryInfo(Path.Combine(directory.FullName, "refs"));
        if (IncludesFramework && (!pack.Exists || Linked(pack)))
        {
            return $"Missing or linked .NET 8 refs directory. {Refresh}";
        }

        var files = directory.EnumerateFiles().ToLookup(file => file.Name, StringComparer.OrdinalIgnoreCase);
        var frameworkFiles = IncludesFramework ? pack.EnumerateFiles().ToLookup(file => file.Name, StringComparer.OrdinalIgnoreCase) : null;
        var target = IncludesFramework ? "net8.0" : "net10.0";
        ILookup<string, FileInfo>? aspNetFiles = null;
        var aspNetVersion = (string?)null;
        var hasRuntime = false;
        var packDirectory = (string?)null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { output.Name };
        foreach (var item in items.EnumerateArray())
        {
            var name = item.GetProperty("Filename").GetString() + ".dll";
            var path = item.GetProperty("FullPath").GetString();
            if (path == null || !Path.IsPathFullyQualified(path) || Path.GetFileName(path) != name
                || item.GetProperty("Extension").GetString() != ".dll" || !seen.Add(name) || item.TryGetProperty("Aliases", out _))
            {
                return $"Ambiguous or unsupported reference '{name}'. {Refresh}";
            }

            var candidates = files;
            var framework = item.TryGetProperty("FrameworkReferenceName", out var declaration) ? declaration.GetString() : null;
            var package = item.TryGetProperty("NuGetPackageId", out var id) ? id.GetString() : null;
            var core = framework == "Microsoft.NETCore.App";
            var aspNet = framework == AspNet || package == AspNet + ".Ref";
            if (aspNet)
            {
                var version = item.TryGetProperty("FrameworkReferenceVersion", out var value) ? value.GetString() : null;
                aspNetVersion ??= version;
                if (framework != AspNet || package != AspNet + ".Ref" || version == null || version != aspNetVersion
                    || !item.TryGetProperty("NuGetPackageVersion", out var packageVersion) || packageVersion.GetString() != version)
                {
                    return $"Expected matching {AspNet} framework and targeting pack metadata for '{name}'.";
                }

                aspNetFiles ??= AspNetPack(project, target, version);
                if (aspNetFiles == null)
                {
                    return $"Cannot verify '{name}'. Use an unconditional {AspNet} FrameworkReference and build with "
                        + $"the same .NET installation as EditBear, with {AspNet}.Ref {version} for {target} under packs. "
                        + "NuGet-cache paths are unsupported.";
                }

                candidates = aspNetFiles;
            }
            else if (core)
            {
                var folder = Path.GetDirectoryName(path);
                if (Path.GetFileName(folder) != target)
                {
                    return Refresh;
                }

                if (frameworkFiles == null)
                {
                    continue;
                }

                packDirectory ??= folder;
                if (folder != packDirectory || Path.GetFileName(Path.GetDirectoryName(folder)) != "ref"
                    || package != "Microsoft.NETCore.App.Ref"
                    || item.GetProperty("NuGetPackageVersion").GetString()?.StartsWith("8.0.", StringComparison.Ordinal) != true)
                {
                    return Refresh;
                }

                candidates = frameworkFiles;
            }

            if (!core && item.TryGetProperty("PathInPackage", out var asset) && asset.GetString()?.StartsWith("lib/", StringComparison.Ordinal) != true)
            {
                return $"Use a package with a copy-local lib asset for '{name}'.";
            }

            var matches = candidates[name].ToList();
            if (aspNet)
            {
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (matches is not [var installed] || !installed.FullName.Equals(path, comparison) || Linked(installed))
                {
                    return $"Use the installed {AspNet}.Ref {aspNetVersion} for {target}. "
                        + $"'{name}' must match its unlinked targeting pack path.";
                }
            }

            if (matches is not [var file] || Linked(file) || file.LastWriteTimeUtc > captured)
            {
                return $"Missing, linked, ambiguous or stale output '{name}'. {Refresh}";
            }

            var identity = AssemblyName.GetAssemblyName(file.FullName);
            if (identity.Name + ".dll" != name || identity.FullName != item.GetProperty("FusionName").GetString())
            {
                return $"Assembly identity mismatch for '{name}'. {Refresh}";
            }

            if (core && name == "System.Runtime.dll" && identity.Version?.Major == 8)
            {
                hasRuntime = true;
            }

            references.Add(file.FullName);
        }

        return references.Count == 0 || IncludesFramework && !hasRuntime ? Refresh : string.Empty;
    }

    private static ILookup<string, FileInfo>? AspNetPack(FileInfo project, string target, string version)
    {
        // Derive the pack from the running installation. Never open the path supplied by the snapshot.
        var runtime = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory());
        if (runtime.Parent is not { Name: "Microsoft.NETCore.App", Parent: { Name: "shared", Parent: { } root } }
            || !Version.TryParse(version, out var patch) || patch.Build < 0 || patch.ToString(3) != version
            || $"net{patch.Major}.{patch.Minor}" != target)
        {
            return null;
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = project.OpenRead();
        using var reader = XmlReader.Create(stream, settings);
        var xml = XElement.Load(reader);
        var targets = xml.Elements("PropertyGroup").Elements("TargetFramework").ToList();
        var declarations = xml.Elements("ItemGroup").Elements("FrameworkReference")
            .Where(item => (string?)item.Attribute("Include") == AspNet).ToList();
        if (xml.Name != "Project" || targets is not [var tfm] || tfm.Value.Trim() != target
            || tfm.AncestorsAndSelf().Any(element => element.Attribute("Condition") != null)
            || declarations is not [var reference]
            || reference.AncestorsAndSelf().Any(element => element.Attribute("Condition") != null))
        {
            return null;
        }

        var path = Path.Combine(root.FullName, "packs", AspNet + ".Ref", version, "ref", target);
        var folder = new DirectoryInfo(path);
        return HasLinkedAncestor(folder) ? null : folder.EnumerateFiles().ToLookup(file => file.Name, StringComparer.OrdinalIgnoreCase);
    }

    private static bool HasLinkedAncestor(DirectoryInfo directory)
    {
        for (var folder = directory; folder != null; folder = folder.Parent)
        {
            if (!folder.Exists || Linked(folder))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Linked(FileSystemInfo entry)
    {
        return entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }
}
