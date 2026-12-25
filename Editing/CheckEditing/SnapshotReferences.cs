using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace EditBear.Editing;

public class SnapshotReferences
{
    private const string Invalid = "Refresh obj/EditBear.references.json using a successful build.";
    private const string Framework = "Microsoft.AspNetCore.App";

    public string? Read(string project, List<string> libraries)
    {
        var folder = new FileInfo(project).Directory;
        if (folder == null || folder.EnumerateFiles("*.csproj").Count() != 1)
        {
            return Invalid;
        }

        var path = Path.Combine(folder.FullName, "obj", "EditBear.references.json");
        var snapshot = JsonNode.Parse(File.ReadAllText(path));
        var properties = snapshot?["Properties"];
        var target = (string?)properties?["TargetPath"];
        var framework = (string?)properties?["TargetFramework"] ?? "net10.0";
        if (target == null || (string?)properties?["MSBuildProjectFullPath"] != project
            || snapshot?["Items"]?["ReferencePath"] is not JsonArray items || items.Count == 0
            || framework != "net10.0" || !File.Exists(target) || Path.GetFullPath(target) != target)
        {
            return Invalid;
        }

        var output = new FileInfo(target).Directory;
        var assembly = Path.GetFileNameWithoutExtension(project) + ".dll";
        var captured = File.GetLastWriteTimeUtc(path);
        if (output == null || Path.GetFileName(target) != assembly || output.Name != framework
            || output.Parent?.Name is not ("Debug" or "Release") || output.Parent.Parent?.Name != "bin"
            || output.Parent.Parent.Parent?.FullName != folder.FullName || File.GetLastWriteTimeUtc(target) > captured
            || File.GetLastWriteTimeUtc(project) > captured || Linked(target, folder.FullName) || Linked(path, folder.FullName))
        {
            return Invalid;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items.OfType<JsonObject>())
        {
            var name = (string?)item["Filename"];
            if (name == null || name != Path.GetFileName(name) || !names.Add(name) || (string?)item["Extension"] != ".dll")
            {
                return Invalid;
            }

            var reference = (string?)item["FrameworkReferenceName"];
            if (reference == "Microsoft.NETCore.App")
            {
                continue;
            }

            if (reference == Framework)
            {
                var failure = AspNet(project, item, name, libraries);
                if (failure != null)
                {
                    return failure;
                }

                continue;
            }

            var dll = Path.Combine(output.FullName, name + ".dll");
            if (!File.Exists(dll) || Linked(dll, folder.FullName) || File.GetLastWriteTimeUtc(dll) > captured
                || AssemblyName.GetAssemblyName(dll).FullName != (string?)item["FusionName"])
            {
                return Invalid;
            }

            libraries.Add(dll);
        }

        return null;
    }

    private bool Linked(string file, string root)
    {
        var path = file;
        while (path != null && path != root)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }

            path = Path.GetDirectoryName(path);
        }

        return path == null;
    }

    private string? AspNet(string project, JsonObject item, string name, List<string> libraries)
    {
        var settings = XDocument.Load(project);
        var refs = settings.Descendants("FrameworkReference").ToList();
        var version = (string?)item["NuGetPackageVersion"];
        var runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var root = new DirectoryInfo(runtime).Parent?.Parent?.Parent;
        if (refs.Count != 1 || (string?)refs[0].Attribute("Include") != Framework || root == null
            || settings.Descendants().Attributes("Condition").Any() || version == null || version != Path.GetFileName(version)
            || (string?)item["NuGetPackageId"] != Framework + ".Ref" || (string?)settings.Descendants("TargetFramework").FirstOrDefault() != "net10.0")
        {
            return $"Check the {Framework} reference and target.";
        }

        var dll = Path.Combine(root.FullName, "packs", Framework + ".Ref", version, "ref", "net10.0", name + ".dll");
        if (!File.Exists(dll) || (string?)item["FullPath"] != dll || Linked(dll, root.FullName)
            || AssemblyName.GetAssemblyName(dll).FullName != (string?)item["FusionName"])
        {
            return $"Expected a matching {Framework} targeting pack.";
        }

        libraries.Add(dll);
        return null;
    }
}
