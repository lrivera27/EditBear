using System.Reflection;
using System.Text.Json;

namespace EditBear.EditSource;

internal static class EditProjectReferences
{
    private const string Refresh = "Refresh obj/EditBear.references.json with a trusted build. See edit --help project-references.";

    public static string Load(string root, List<string> references)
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
            if (properties.GetProperty("MSBuildProjectFullPath").GetString() != project.FullName
                || FindOutput(project, target) is not { } output || output.LastWriteTimeUtc > snapshot.LastWriteTimeUtc)
            {
                return Refresh;
            }

            var items = document.RootElement.GetProperty("Items").GetProperty("ReferencePath");
            return ReadReferences(items, output, snapshot.LastWriteTimeUtc, references);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or BadImageFormatException)
        {
            return Refresh;
        }
    }

    // Compare with known local outputs. Never follow paths supplied by the JSON.
    private static FileInfo? FindOutput(FileInfo project, string? target)
    {
        if (project.DirectoryName is not { } root)
        {
            return null;
        }

        var name = Path.ChangeExtension(project.Name, ".dll");
        foreach (var configuration in new[] { "Debug", "Release" })
        {
            var path = Path.Combine(root, "bin", configuration, "net10.0", name);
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

    private static string ReadReferences(JsonElement items, FileInfo output, DateTime captured, List<string> references)
    {
        if (output.Directory is not { } directory)
        {
            return Refresh;
        }

        var files = directory.EnumerateFiles().ToLookup(file => file.Name, StringComparer.OrdinalIgnoreCase);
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

            // EditBear already supplies the runtime framework metadata
            if (item.TryGetProperty("FrameworkReferenceName", out var framework) && framework.GetString() == "Microsoft.NETCore.App")
            {
                continue;
            }

            if (item.TryGetProperty("PathInPackage", out var asset) && asset.GetString()?.StartsWith("lib/", StringComparison.Ordinal) != true)
            {
                return $"Use a package with a copy-local lib asset for '{name}'.";
            }

            var matches = files[name].ToList();
            if (matches is not [var file] || Linked(file) || file.LastWriteTimeUtc > captured)
            {
                return $"Missing, linked, ambiguous or stale output '{name}'. {Refresh}";
            }

            var identity = AssemblyName.GetAssemblyName(file.FullName);
            if (identity.Name + ".dll" != name || identity.FullName != item.GetProperty("FusionName").GetString())
            {
                return $"Assembly identity mismatch for '{name}'. {Refresh}";
            }

            references.Add(file.FullName);
        }

        return references.Count == 0 ? Refresh : string.Empty;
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
