using System.Text.RegularExpressions;
using EditBear.Writing;

namespace EditBear.Editing;

public class ReadEditProjectUseCase : IUseCase<EditProject, ReadEditProjectResult>
{
    private const string Imports = "global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks; global using System.Net.Http;";

    public Result<ReadEditProjectResult> Execute(EditProject request)
    {
        try
        {
            // Overlay every planned edit, including explicit targets outside the project walk
            var sources = new ProjectFiles().ReadFiles(request.Directory, request.Changes, request.Targets);

            // Include the compiler's implicit namespaces for projects that enable them
            var project = request.References.Project;
            var options = project == null ? "" : File.ReadAllText(project);

            if (Regex.IsMatch(options, @"<ImplicitUsings>\s*(?:enable|true)\s*</ImplicitUsings>", RegexOptions.IgnoreCase))
                sources.Add(new SourceChange { Path = "ImplicitUsings.g.cs", Original = Imports, Text = Imports });

            // Prefer a captured build only for explicit project reference checks
            var snapshot = SnapshotProject(request);
            var result = new ReadEditProjectResult
            {
                Sources = sources,
                Changes = request.Changes,
                Strict = request.References.Required,
                SnapshotProject = snapshot
            };

            return new Result<ReadEditProjectResult>.Success(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<ReadEditProjectResult>.Failure(exception.Message);
        }
    }

    private string? SnapshotProject(EditProject request)
    {
        if (!request.References.Required || request.References.Project == null)
            return null;

        var snapshot = Path.Combine(request.Directory.FullName, "obj", "EditBear.references.json");

        return File.Exists(snapshot) ? request.References.Project : null;
    }
}
