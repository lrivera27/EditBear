using System.Xml;

namespace EditBear.Discovery;

public class InspectProjectsUseCase
{
    public ProjectMapResult Execute(DirectoryInfo root, IEnumerable<FileInfo> files)
    {
        var result = new ProjectMapResult();
        try
        {
            foreach (var file in files.Where(IsProject))
            {
                var path = Path.GetRelativePath(root.FullName, file.FullName);
                var project = DescribeProject(file, path);
                result.Projects.Add(project);
            }

            return result;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return new ProjectMapResult { Error = $"Project inspection failed. {exception.Message}" };
        }
    }

    private string DescribeProject(FileInfo file, string path)
    {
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
        return path + dependencies + libraries;
    }

    private bool IsProject(FileInfo file)
    {
        return file.Extension.ToLowerInvariant() is ".csproj" or ".vbproj";
    }
}
