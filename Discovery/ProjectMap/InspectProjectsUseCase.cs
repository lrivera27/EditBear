using System.Xml;

namespace EditBear.Discovery;

public class InspectProjectsUseCase : IUseCase<DiscoverFilesResult<DiscoverFilesRequest>, ProjectMapResult>
{
    private const string CSharpProjectExtension = ".csproj";
    private const string VisualBasicProjectExtension = ".vbproj";
    private const string IncludeAttribute = "Include";
    private const string ProjectReferenceElement = "ProjectReference";
    private const string PackageReferenceElement = "PackageReference";

    public Result<ProjectMapResult> Execute(DiscoverFilesResult<DiscoverFilesRequest> input)
    {
        try
        {
            // Select C# and Visual Basic projects in input order
            var projects = input.Files.Where(IsProject);

            // Describe each project by its relative path and declared references
            var root = new DirectoryInfo(input.Request.ScanPath);
            var descriptions = projects
                .Select(file => DescribeProject(root, file))
                .ToList();

            var result = new ProjectMapResult { Projects = descriptions };

            return new Result<ProjectMapResult>.Success(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return new Result<ProjectMapResult>.Failure($"Project inspection failed. {exception.Message}");
        }
    }

    private bool IsProject(FileInfo file)
    {
        return file.Extension.ToLowerInvariant() is CSharpProjectExtension or VisualBasicProjectExtension;
    }

    private string DescribeProject(DirectoryInfo root, FileInfo file)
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
            if (reader.NodeType != XmlNodeType.Element || reader.GetAttribute(IncludeAttribute) is not { Length: > 0 } name)
            {
                continue;
            }

            if (reader.LocalName.Equals(ProjectReferenceElement, StringComparison.OrdinalIgnoreCase))
            {
                references.Add(name);

                continue;
            }

            if (reader.LocalName.Equals(PackageReferenceElement, StringComparison.OrdinalIgnoreCase))
            {
                packages.Add(name);
            }
        }

        return FormatProject(path, references, packages);
    }

    private string FormatProject(string path, List<string> references, List<string> packages)
    {
        var projectNames = references.Distinct();
        var packageNames = packages.Distinct();
        var dependencies = references.Count == 0 ? string.Empty : $" -> {string.Join(", ", projectNames)}";
        var libraries = packages.Count == 0 ? string.Empty : $" | packages: {string.Join(", ", packageNames)}";

        return path + dependencies + libraries;
    }
}
