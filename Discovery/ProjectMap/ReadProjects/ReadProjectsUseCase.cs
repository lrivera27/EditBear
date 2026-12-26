using System.Xml;

namespace EditBear.Discovery;

public class ReadProjectsUseCase : IUseCase<ReadProjectsRequest, ProjectMapResult>
{
    private const string CSharpProject = ".csproj";
    private const string VisualBasicProject = ".vbproj";
    private const string ProjectReference = "ProjectReference";
    private const string PackageReference = "PackageReference";
    private const string Include = "Include";

    public Result<ProjectMapResult> Execute(ReadProjectsRequest request)
    {
        try
        {
            // Select C# and Visual Basic projects in discovery order
            var files = request.Files.Where(IsProject);

            // Read all declared references before returning a complete map
            var projects = files
                .Select(file => ReadProject(request.WorkspacePath, file))
                .ToList();
            var map = new ProjectMapResult { Projects = projects };

            return new Result<ProjectMapResult>.Success(map);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return new Result<ProjectMapResult>.Failure($"Project inspection failed. {exception.Message}");
        }
    }

    private bool IsProject(FileInfo file)
    {
        return file.Extension.ToLowerInvariant() is CSharpProject or VisualBasicProject;
    }

    private MappedProject ReadProject(string workspacePath, FileInfo file)
    {
        var relativePath = Path.GetRelativePath(workspacePath, file.FullName);

        // Read declarations only. Never evaluate MSBuild, follow imports or resolve external entities
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = file.OpenRead();
        using var reader = XmlReader.Create(stream, settings);

        return ReadDeclarations(reader, relativePath);
    }

    private MappedProject ReadDeclarations(XmlReader reader, string relativePath)
    {
        var projects = new List<string>();
        var packages = new List<string>();

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.GetAttribute(Include) is not { Length: > 0 } name)
            {
                continue;
            }

            if (reader.LocalName.Equals(ProjectReference, StringComparison.OrdinalIgnoreCase))
            {
                projects.Add(name);

                continue;
            }

            if (reader.LocalName.Equals(PackageReference, StringComparison.OrdinalIgnoreCase))
            {
                packages.Add(name);
            }
        }

        return new MappedProject
        {
            RelativePath = relativePath,
            ProjectReferences = projects
                .Distinct()
                .ToList(),
            PackageReferences = packages
                .Distinct()
                .ToList()
        };
    }
}
