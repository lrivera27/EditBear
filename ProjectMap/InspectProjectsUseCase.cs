using System.Xml;
using EditBear.FileEdits;

namespace EditBear.ProjectMap;

internal class InspectProjectsUseCase
{
    public List<string> Execute(DirectoryInfo root)
    {
        var projects = new List<string>();
        foreach (var file in SourceFiles.Enumerate(root, IsProject))
        {
            var path = Path.GetRelativePath(root.FullName, file.FullName);
            var references = new List<string>();
            var packages = new List<string>();

            // Read declarations only. Never evaluate MSBuild, follow imports or resolve external entities
            using var stream = file.OpenRead();
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.GetAttribute("Include") is not { Length: > 0 } name)
                {
                    continue;
                }

                if (reader.LocalName.Equals("ProjectReference", StringComparison.OrdinalIgnoreCase))
                {
                    references.Add(name);
                }
                else if (reader.LocalName.Equals("PackageReference", StringComparison.OrdinalIgnoreCase))
                {
                    packages.Add(name);
                }
            }

            var projectNames = references.Distinct();
            var packageNames = packages.Distinct();
            var dependencies = references.Count == 0 ? string.Empty : $" -> {string.Join(", ", projectNames)}";
            var libraries = packages.Count == 0 ? string.Empty : $" | packages: {string.Join(", ", packageNames)}";
            projects.Add(path + dependencies + libraries);
        }

        return projects;
    }

    private static bool IsProject(string name)
    {
        return Path.GetExtension(name).ToLowerInvariant() is ".csproj" or ".vbproj";
    }
}
